# Xiaomi Smart Band 10 (Vela OS): протокол синхронізації й керування, опис для реалізації

Джерела: Mi Fitness 3.60.0 (Android, усі dex-файли), прошивка `vela_ap.bin`, дамп даних застосунку (iOS). Усе виведено з байткоду й дизасемблювання, **на живому браслеті не перевірялося**. Ступінь певності: «підтверджено» = прямо видно в коді; «виведено» = логічний висновок; «не встановлено» = не знайдено.

## Частина 1. Покроковий план реалізації клієнта

### 1.1. Шари, у порядку знизу вгору
1. **BLE**: власний сервіс `miwear` (також є RFCOMM/SPP). Підтверджено за рядками прошивки.
2. **SAR** (V1 і V2): ділить дані на пакети, підтверджує прийом, повторює втрачені. Логічні канали V2: `PB` (команди), `MASS` (файли), `OTA`, `NETWORK`, `LYRA`.
3. **Прив'язка й автентифікація**: команди типу 1 (див. таблицю: 1,0 / 1,17 / 1,18 / 1,19 / 1,25). Після входу сесія шифрується AES (CCM/CTR).
4. **WearPacket** (protobuf, nanopb): `{type, id, payload}`.
5. **Команди здоров'я** (type 8) і **файли даних** через MASS.

### 1.2. Що вже розібрано достатньо для коду
- Структура WearPacket і всі пари type/id (таблиця в частині 4).
- Запити й підтвердження даних: (8,1), (8,2), (8,3), (8,4), (8,5).
- Формат Data ID, збірка файлів із сегментів MASS, CRC32.
- Парсери звітів (денний, нічний сон, денний сон, вага, профіль) і поминутних записів, формат ручних вимірювань.
- Налаштування моніторингу: SpO2, пульс, сон, стрес (частина 2).

### 1.3. Що **не** розібрано і блокує повну реалізацію з нуля
- **Байтова розкладка шару SAR** (заголовок, нумерація, підтвердження, повтори): окремо не розкладалася.
- **Прив'язка й вивід ключів сесії**: у таблиці є команди й структури (типи 1), але алгоритм виводу ключа й параметри AES (nonce, лічильник) не розкладені. Ключі прив'язаного застосунку лежать у Mi Fitness, а не в прошивці.
- Розкладка спортивних записів і звітів, масивів AllDaySleep, `res_status`.
Без цих трьох пунктів власний клієнт з нуля не підключиться; реалістичний шлях: спершу відтворити прив'язку за командами типу 1, потім решту.

### 1.4. Алгоритм синхронізації даних (виведено з коду застосунку)
```
connect BLE -> SAR -> auth (type 1) -> session encrypted
send (8,1) today-ids   (payload: qya.case5 = r1b{1: reason})   -> list of 7-byte Data IDs
send (8,2) history-ids                                         -> list of 7-byte Data IDs
for each id not yet stored:
    if one id : send (8,4) payload = 7 bytes
    if several: send (8,3) payload = N*7 bytes
    receive MASS file: segments (u16 seq, u16 total, data), reassemble
    if crc enabled: last 4 bytes = CRC32 of the rest, check it
    first 7 bytes = Data ID, rest = body -> parser by (dataType, dailyType/sportType, fileType, version)
    on success: send (8,5) confirm with the same 7 bytes
```
Таймаут виклику в застосунку 60 с. Дані «досліджень» мають паралельний набір: (8,71), (8,72), (8,73/74), (8,75).

### 1.5. Керування моніторингом
Схема «прочитати весь конфіг, змінити одне поле, записати весь конфіг». Читання: (8,8) SpO2, (8,10) пульс і сон, (8,14) стрес. Запис: (8,9), (8,11), (8,15). Поля підтримки функцій беруться з відповіді браслета. Деталі в частині 2.

### 1.6. Відображення в Apple Health (HealthKit)
| дані браслета | HealthKit | примітка |
|---|---|---|
| SpO2 (поминутний байт, ручний, сон) | `oxygenSaturation` | значення 0.93–0.99 (частки), нулі й відсутні пропускати |
| пульс (поминутний `hr`, ручний) | `heartRate` (уд/хв) | 0 = немає |
| кроки | `stepCount` | поминутні записи, поле `steps` (14 біт у версії ≥2) |
| калорії | `activeEnergyBurned` | поле `calories`, одиниці уточнити на реальних даних |
| сон | `sleepAnalysis` | фази в звіті сну (state: у дампі бачили 2, 3, 4; відповідність фаз не перевірена) |
| стрес | немає аналога | зберігати окремо |
| температура | `bodyTemperature` | u16 /100 °C (ручні вимірювання) |
| тиск | `bloodPressureSystolic/Diastolic` | u16, u16, з ручних вимірювань |
Підсумки (мінімум, середнє, максимум) у HealthKit не передавати, їх рахує сама система.

### 1.7. Перевірка на дампі застосунку (SpO2)
Значення цілі 93–99 %, нулів у базі немає; мітки кратні 60 с; крок найчастіше 600 с; разові виміри лежать у ключі `single_spo2`; денний звіт має min/avg/max/останнє/пропуски; запис сну має `min_spo2`, `avg_spo2`, `max_spo2`. Сирих байтів у дампі немає, тому поведінка нульових і порожніх значень у файлах від браслета не підтверджена.

---

## Частина 2. Протокол даних (за APK)


### 1. WearPacket: підтверджені номери (тип 8 = Fitness)

| id | призначення | відправник у застосунку |
|---|---|---|
| 1 | список ID за сьогодні (у payload є число-причина) | `getTodayFitnessIds` |
| 2 | список ID за історію | `getHistoryFitnessIds` |
| 3 | запит кількох ID (масив ID, довжина ≠ 7) | `requestFitnessIds` |
| 4 | запит одного ID (довжина рівно 7 байтів) | `requestFitnessIds` |
| 5 | підтвердження одного ID (7 байтів) | `confirmFitnessId` |

Різниця між 3 і 4 з'ясована: 4 — один ID, 3 — пакет ID. Це збігається з тим, що я раніше відновив із прошивки (обробники 3/4 спільні). Таймаут виклику — 60 с.

### 2. Data ID (7 байтів, little-endian)

| зсув | розмір | поле |
|---|---|---|
| 0 | u32 | мітка часу (UTC, с) |
| 4 | i8 | часовий пояс у кроках по 15 хв (`tzIn15Min`) |
| 5 | u8 | версія формату |
| 6 | u8 | біт 7 = dataType (0 daily, 1 sport); біти 2–6 = dailyType або sportType; біти 0–1 = fileType |

Так розкладається «u16 + u8» із 7-байтового запису, який раніше був невідомий.

fileType: 0 = RECORD, 1 = REPORT, 2 = GPS, 3 = RECOVER_RATE.

dailyType: 0 DAILY_ACTIVITY_DATA, 1 DISTRIBUTE, 2 DAY_SLEEP, 3 NIGHT_SLEEP, 4 AVERAGE, 5 PROFILE, 6 MANUAL_MEASURE, 7 SLEEP_LIFEQ, 8 SLEEP_MI_DEV, 9 ABNORMAL_RECORD, 10 WEIGHT_RECORD, 11 ECG_MEASURE, 12 TEMPERATURE_MEASURE, 31 ECG.

Серверний ID: 6 байтів для daily (без байта типу), 7 для sport (sportType замість байта типу). Тіло файла починається з серверного ID, за ним 0x00, потім біти валідності (`dataValid`).

### 3. Передача файла (MASS)

Кожен сегмент: u16 sequence, u16 total, далі корисне навантаження. Після збирання всіх сегментів: якщо ввімкнено CRC32, останні 4 байти — CRC32 решти (при невідповідності: «check crc32 failed»). Потім перші 7 байтів — Data ID, решта — тіло, яке йде в парсер `FitnessDataProcessor` → `parseAndRecordDailyData` / `parseAndRecordSportData`.

### 4. Поля (ID полів у парсерах, схема «поле → значення з бітом валідності»)

**DailyReport (звіт за день):** 0 steps, 1 calories, 2 curHr, 3 restHr, 4 maxHr, 5 maxHrTime, 6 minHr, 7 minHrTime, 8 avgHr, 9 avgStress, 10 maxStress, 11 minStress, 12 validStand, 13 totalCalories, 14 recoveryTime, 15 curSpo2, 16 maxSpo2, 17 maxSpo2Time, 18 minSpo2, 19 minSpo2Time, 20 avgSpo2, 21 dayTrainingLoad, 22 weekTrainingLoad, 23 trainingLoadLevel, 24/25/26 vitality (low/medium/high), 27 total7daysVitality, 28 suggestActivityType, 29 suggestActivityDuration, 30 physicalFitnessStatus, 31 physicalFitnessLevel, 32 fatigueLevel, 33 physicalStatusStress.

**DailyRecord (поминутні записи):** 0 includeSleep, 1 includeAbHr, 2 steps, 3 activityType, 4 calories, 5 activityHILevel, 6 sportType, 7 distance, 8 hr, 9 energy, 10 sleepMode, 11 totalCal, 12 energyState, 13 energyStateValue, **14 spo2**, 15 pressure, 16 hrPreAbnormal, 17 lightValue, 18 bodyMomentum.

**NightSleep (звіт сну):** 0 totalScore, 1 qualityScore, 2 durationScore, 3 summary, 4 advice, 5 sleepDuration, 6 bedTime, 7 wakeupTime, 8 recoveryScore, 9 nervousScore, 10 awakeCount, 11 deepDuration, 12 lightDuration, 13 remDuration, 14 awakeDuration, 15 friendlyTotalScore, 16 sleepTime, 17 sleepState.

**AllDaySleep:** 0 bedTime, 1 wakeupTime, 2 sleepQuality, 3 hr, **4 sp02**, 5 snoreDecibel, 6 sleepEfficiency, 7 entrySleepDuration, 8 linBedDuration, 9 goBedTime, 10 leaveBedTime, 11 hrv, 255 isSleepFinish.

**AbnormalRecord:** 251 recordCount, 252 abnormalSetValue, 253 abnormalType, 254 endTime, 255 startTime.

Поле SpO2 є і в поминутному записі, і в звіті сну, і в денному звіті, тож `_bo` — це відсотки SpO2.

### 5. Що ще не розібрано

- Ширини полів (байти/біти) і порядок: вони задані в таблицях `OneDimenDataType` / `FourDimenDataType` у `FitnessDataBaseParser` і в статичних ініціалізаторах парсерів. Їх треба прочитати окремо.
- Довжини блоків валідності за версіями: `FitnessDataValidity` (`getDailyReportValidityLen` та інші).
- Поля protobuf усередині запитів 1 і 2 (структура `r1b` з одним числовим полем «причина»; відповідь зі списком ID).
- Коди `res_status` для разових вимірювань (тема `daily_measure`).

---

### 6. Розкладка байтів (розібрано з парсерів)

Правило для «одновимірних» файлів (звіти): після заголовка іде **бітова карта валідності**. Бітів стільки, скільки полів у таблиці нижче, по порядку; біт старшим розрядом уперед (поле №0 = біт 7 першого байта). Значення йдуть далі **лише для полів з бітом 1 і з «з версії» ≤ версії у Data ID**, у тому ж порядку, little-endian, знакові (якщо не позначено інакше), float — 4 байти.

Довжина карти валідності залежить від версії й типу (`FitnessDataValidity.get…ValidityLen`); сам заголовок файла: серверний ID + 0x00 + карта.


#### DailyReportParser

| № | поле | байтів | з версії |
|---|---|---|---|
| 0 | steps | 4 | 1 |
| 1 | calories | 2 | 1 |
| 2 | curHr | 1 | 1 |
| 3 | restHr | 1 | 1 |
| 4 | maxHr | 1 | 1 |
| 5 | maxHrTime | 4 | 1 |
| 6 | minHr | 1 | 1 |
| 7 | minHrTime | 4 | 1 |
| 8 | avgHr | 1 | 1 |
| 9 | avgStress | 1 | 1 |
| 10 | maxStress | 1 | 1 |
| 11 | minStress | 1 | 1 |
| 12 | validStand | 3 | 1 |
| 13 | totalCalories | 2 | 2 |
| 14 | recoveryTime | 2 | 2 |
| 15 | curSpo2 | 1 | 3 |
| 16 | maxSpo2 | 1 | 3 |
| 17 | maxSpo2Time | 4 | 3 |
| 18 | minSpo2 | 1 | 3 |
| 19 | minSpo2Time | 4 | 3 |
| 20 | avgSpo2 | 1 | 3 |
| 21 | dayTrainingLoad | 2 | 4 |
| 22 | weekTrainingLoad | 2 | 4 |
| 23 | trainingLoadLevel | 1 | 4 |
| 24 | dayLowIntensityVitality | 1 | 5 |
| 25 | dayMediumIntensityVitality | 1 | 5 |
| 26 | dayHighIntensityVitality | 1 | 5 |
| 27 | total7daysVitality | 2 | 5 |
| 28 | suggestActivityType | 1 | 5 |
| 29 | suggestActivityDuration | 1 | 5 |
| 30 | physicalFitnessStatus | 2 | 6 |
| 31 | physicalFitnessLevel | 2 | 6 |
| 32 | fatigueLevel | 2 | 6 |
| 33 | physicalStatusStress | 2 | 6 |

#### NightSleepParser

| № | поле | байтів | з версії |
|---|---|---|---|
| 0 | totalScore | 1 | 1 |
| 1 | qualityScore | 1 | 1 |
| 2 | durationScore | 1 | 1 |
| 3 | summary | 1 | 1 |
| 4 | advice | 1 | 1 |
| 5 | sleepDuration | 2 | 1 |
| 6 | bedTime | 4 | 1 |
| 7 | wakeupTime | 4 | 1 |
| 8 | recoveryScore | 1 | 1 |
| 9 | nervousScore | 1 | 1 |
| 10 | awakeCount | 1 | 1 |
| 11 | deepDuration | 2 | 1 |
| 12 | lightDuration | 2 | 1 |
| 13 | remDuration | 2 | 1 |
| 14 | awakeDuration | 2 | 1 |
| 15 | friendlyTotalScore | 1 | 2 |
| 16 | sleepTime | 4 | 1 |
| 17 | sleepState | 1 | 1 |

#### DaytimeSleepParser

| № | поле | байтів | з версії |
|---|---|---|---|
| 0 | sleepDuration | 2 | 1 |
| 1 | sleepTime | 4 | 1 |
| 2 | sleepState | 1 | 1 |

#### WeightRecordParser

| № | поле | байтів | з версії |
|---|---|---|---|
| 0 | time | 4 | 1 |
| 1 | weight | 2 | 1 |
| 2 | bmi | 2 | 1 |
| 3 | bodyMoistureRate | 2 | 1 |
| 4 | boneSaltRate | 2 | 1 |
| 5 | proteinRate | 2 | 1 |
| 6 | bodyFatRate | 2 | 1 |
| 8 | bodyFatMass | 2 | 1 |
| 9 | muscleMass | 2 | 1 |
| 10 | boneMass | 2 | 1 |
| 11 | proteinMass | 2 | 1 |
| 12 | basalMetabolism | 2 | 1 |

#### UserProfileParser

| № | поле | байтів | з версії |
|---|---|---|---|
| 0 | height | 1 | 1 |
| 1 | weight | 4 | 1 |
| 2 | birth | 4 | 1 |
| 3 | gender | 1 | 1 |
| 4 | v02max | 1 | 1 |
| 5 | maxHr | 2 | 1 |
| 6 | historyMinHr | 1 | 1 |
| 7 | historyMaxHr | 2 | 1 |
| 8 | goalCalorie | 2 | 1 |
| 9 | goalSteps | 2 | 1 |
| 10 | maximalMet | 4 | 2 |
| 11 | goalValidStand | 1 | 3 |
| 12 | goalSleepDuration | 2 | 3 |
| 13 | goalMHIntensity | 2 | 4 |

#### DailyRecord / AllDaySleep / ECG

Поминутні записи (`DailyRecord`) і масиви в `AllDaySleep` кодуються «чотиривимірним» бітовим форматом (`FourDimenDataInfo`: поле розбито на low/middle/high частини з бітовими зсувами). Ширини для них ще не розкладено; відомо лише, що мінімальний запис має поля steps, activityType, calories, sportType, distance, hr, spo2, pressure та інші з розділу 4. У `AllDaySleep` значення hr і sp02 — по 1 байту, snoreDecibel — 4 байти.


---

### 7. Поминутний запис (DailyRecord, dailyType 0, fileType RECORD) — розібрано

Тіло файла — підряд однакові записи, по одному на хвилину (інтервал підтверджується форматом `_bo`/`_hr` з прошивки: 60 с). Довжина запису = сума розмірів полів, у яких біт «exist» = 1.

**Бітова карта валідності:** по одному півбайту (4 біти) на кожне поле, що діє для цієї версії; перше поле — у старшому півбайті першого байта. Біти півбайта: `8` = поле присутнє (exist), `4` = є «high»-частина, `2` = є «middle»-частина, `1` = є «low»-частина. Поля, чия «з версії» більша за версію у Data ID (або «до версії» менша), півбайта не мають і пропускаються.

**Читання значення:** ціле little-endian на `розмір` байтів. Якщо частина займає весь розмір — береться ціле. Інакше `(значення >> початковий_біт) & ((1 << ширина) − 1)`.

| № | розмір | частини (біти) для версії 1 | частини (біти) для версій ≥2 | з версії |
|---|---|---|---|---|
| 1 | 2 | includeSleep [15], includeAbHr [14], steps [0..13] | includeAbHr [14], steps [0..13] | 1 / 2 |
| 2 | 1 | activityType [4..7], calories [0..3] | activityType [6..7], calories [0..5] | 1 / 2 |
| 3 | 1 | activityHILevel [5..7], sportType [0..4] | те саме | 1 / 2 |
| 4 | 2 | distance (ціле) | те саме | 1 / 2 |
| 5 | 1 | hr (ціле) | те саме | 1 / 2 |
| 6 | 1 | energy (ціле) | те саме | 1 / 2 |
| 7 | 2 | sleepMode [13..15], energyState [11..12], energyStateValue [0..10] | totalCal [10..15], energyState [8..9], energyStateValue [0..7] | 1 / 2 |
| 8 | 1 | — | **spo2** (ціле, %) | 3 |
| 9 | 1 | — | pressure (стрес, ціле) | 3 |
| 10 | 1 | hrPreAbnormal (динамічне поле) | hrPreAbnormal (динамічне) | 1 / 2 |
| 11 | 2 | — | lightValue | 4 |
| 12 | 2 | — | bodyMomentum | 4 |

(Версія 1 використовує окрему таблицю; усі версії ≥2 — одну таблицю, в якій поля 8–9 мають умову «версія ≥3», а 11–12 — «версія ≥4».)

Висновок для SpO2: у версії формату ≥3 кожна хвилина має 1 байт `spo2` (відсотки), і він присутній лише тоді, коли в півбайті поля стоїть біт «exist». Це збігається з даними застосунку: значення раз на ~10 хв, кратні 60 с.

### 8. Разові вимірювання (MANUAL_MEASURE, dailyType 6) — розібрано

Тіло — послідовність записів, поки вистачає 5 байтів:

| зсув | розмір | зміст |
|---|---|---|
| 0 | u32 | мітка часу |
| 4 | u8 | версія Data ID = 1: тип вимірювання; версія ≥ 2: молодший півбайт = тип, старший = довжина даних |
| 5 | n | значення |

Типи: 1 = пульс, 2 = **SpO2**, 3 = стрес, 4 = температура, 5 = тиск. Довжина даних: 1 байт (u8), 2 байти (u16) або сирі байти.

- Температура (версія ≥2): u16 шкіри, u16 тіла, обидва /100 → °C (нуль = немає).
- Тиск: u16 систолічний, u16 діастолічний, u8 пульс, u8 статус виміру.

Це застосунковий формат файла. Тема `daily_measure` у прошивці (`type` 2 = SpO2, 3 = стрес) відповідає тим самим типам.

### 9. Що лишається невідомим

- `res_status` (коди результату виміру) є лише на боці браслета; у застосунку немає ні рядка з такою назвою, тому з APK цього не отримати.
- Protobuf-структури всередині команд: назви класів обфусковані (`t3u`, `qya`, `r1b`). Поле «причина» у запиті №1 — одне число; усе інше потребує окремої розкладки.
- Довжини блоків валідності за версіями (`FitnessDataValidity`) — не розкладено, але правило вище достатнє для розбору, якщо довжину карти брати зі заголовка файла.

---

## Частина 2б. Керування моніторингом: зміст полів

`BlePressureSettingViewModel`, моделі `BleSpo2Model`, `BleHeartRateModel`). Усе виведено з байткоду, на пристрої
не перевірялося.

### Загальна схема
- Пакет WearPacket: `type = 8`, `id = <команда>`, payload = повідомлення `qya` (поле 10 пакета), у якому
  заповнене рівно одне поле oneof. Номер поля = число в колонці «поле qya».
- Читання: пакет без payload. Відповідь приходить у тому самому `qya`.
- Запис: застосунок **читає весь конфіг, змінює одне поле і надсилає конфіг назад повністю** (read-modify-write).
  Тому власний клієнт мусить спершу прочитати конфіг і повернути всі поля, яких не змінює (особливо поля,
  що описують підтримку функцій).
- `g2b` = пара «вимикач + значення»: `{1: bool увімкнено, 2: int значення}`.

| Команда | id читання | id запису | поле qya | повідомлення |
|---|---|---|---|---|
| SpO2 | 8 | 9 | 7 | `zxa` |
| Пульс, сон | 10 | 11 | 8 | `jza` |
| Стрес | 14 | 15 | 10 | `c0b` |

### SpO2: `zxa` (8,8 / 8,9)
| поле | тип | зміст |
|---|---|---|
| 1 | bool | **лише читання**: пристрій підтримує режим «цілодобово». Якщо true, до списку режимів додається 2 |
| 2 | int | режим: **0 = вимкнено, 1 = базовий режим (за замовчуванням доступний), 2 = цілодобово**. Кнопка «увімкнути» в застосунку ставить 2, «вимкнути» ставить 0 і скидає сповіщення про низький SpO2 |
| 3 | int | періодичність вимірювань у хвилинах: **10 або 30** |
| 4 | g2b | сповіщення про низький SpO2: `1` = увімкнено, `2` = поріг у %, допустимі **80, 85, 90** |

Режим 1 застосунок описує як стандартний, точну поведінку (лише сон чи ручні вимірювання) з коду не видно.

### Пульс і допомога сну: `jza` (8,10 / 8,11)
| поле | тип | зміст |
|---|---|---|
| 1 | int | **1 = автоматична частота** (відповідає значенню -1 в UI), 0 = використовується інтервал із поля 2 |
| 2 | int | інтервал у хвилинах. Допустимі значення UI: **1, 5, 10, 30**; якщо поле 7 = true, замість 5 доступний **0** (безперервний режим) |
| 3 | bool | сповіщення про високий пульс у стані спокою (вимикач) |
| 4 | int | поріг високого пульсу, уд/хв: **100…150 з кроком 10** |
| 5 | `{1: bool}` | **допомога сну**. Саме наявність повідомлення означає, що функція підтримується; `1` = увімкнено |
| 6 | g2b | сповіщення про високий пульс під час тренування: `1` вимикач, `2` поріг **160…200** |
| 7 | bool | **лише читання**: пристрій підтримує інтервал 0 (безперервний режим) |
| 8 | g2b | сповіщення про низький пульс: `1` вимикач, `2` поріг **40…50 з кроком 5** |
| 9 | int | **дихання уві сні**: 0 = не підтримується, 1 = увімкнено, 2 = вимкнено |
| 10 | int | «здоров'я серця» (виявлення аномалій): **1 = вимкнено, 2 = увімкнено** (`setHrHeathySwitch`) |
| 11 | int | **пульс уві сні**: 0 = не підтримується, 1 = увімкнено, 2 = вимкнено |

Примітки:
- Якщо поле 3 = true, а після зміни частоти попередження стають недоступними (`isWarningAvailable`), застосунок
  скидає поле 3 і вимикач у полі 8.
- Поля 9 і 11 застосунок ставить у 1 або 2 одночасно з полем 5.

### Стрес: `c0b` (8,14 / 8,15)
| поле | тип | зміст |
|---|---|---|
| 1 | bool | цілодобове вимірювання стресу |
| 2 | g2b | сповіщення про високий стрес: `1` вимикач (`2` значення в UI не змінюється) |

### Що це означає для власного iOS-клієнта
1. Спочатку читаємо потрібний конфіг (8,8 / 8,10 / 8,14) і зберігаємо його.
2. Змінюємо одне поле, решту повертаємо як є, надсилаємо запис (8,9 / 8,11 / 8,15).
3. Поля «підтримується» (zxa.1, jza.5, jza.7, jza.9, jza.11) беремо з відповіді і не вигадуємо.
4. Перевірки на самому пристрої не було: відхилення значень і реакцію на непідтримувані поля треба
   перевіряти на живому браслеті.

### Ще не розібрано
- (8,15): статус відповіді та точна роль `g2b.2` у стресі.
- Команди налаштування сидіння (8,12/13), ЕКГ (8,18/19), тиск (8,17), вони без структури в таблиці.
- Режим SpO2 = 1: що саме вимірюється.

---

## Частина 3. Деталі з боку прошивки (SpO2, сон, теми)

Уточнення: у цій частині є фрази «не встановлено» щодо різниці між (8,3) і (8,4) та розкладки Data ID. Вони **застарілі**: це з'ясовано з APK у частині 2 (3 = пакет ID, 4 = один ID, Data ID розкладено).

### 2. Формат запису SpO2 (прошивка)

#### 2.1. Файл `<час>_bo` (кисень уві сні)

Шлях: `/data/fitness/cache/sleep/<час>_bo`. Той самий код читає й `<час>_hr` (пульс), різниця лише в імені файла.

Підтверджено з коду читання (`AlgoSlp`):

| Частина | Розмір | Що |
|---|---|---|
| Заголовок | 4 байти (u32, little-endian) | Час початку запису (UTC, секунди). Читається першим |
| Далі | 1 байт на значення | **Одне значення на кожні 60 секунд** |

- Крок 60 секунд: код ділить різницю часів на `0x3C` (60) і так обчислює зсув у файлі. Позиція байта = 4 + (час − час початку) / 60.
- Значення 0 вважається «немає вимірювання»: код при розрахунку середнього пропускає нульові байти. Лог читання: `ave:%d sum:%lu cnt:%lu`.
- Розмір читається шматками по 20 байт, але кожен байт обробляється окремо. Тобто **це не 20-байтові структури**.

Виведено, не перевірено: байт у `_bo` це відсоток SpO2, у `_hr` це удари на хвилину. Код однаково обробляє обидва файли, тому зміст визначається лише іменем. Перевірити можна на реальному файлі.

Невідомо: чи число в імені файла це початок сну.

#### 2.2. Тема `daily_measure` (разові вимірювання)

Підтверджено: структура **20 байт** (розмір у таблиці тем), поля за зсувами з обробників застосунку «Кисень» і «Стрес». Порядок байтів little-endian.

| Зсув | Розмір | Поле | Що відомо |
|---|---|---|---|
| 0 | u32 | `timestamp_utc` | Час вимірювання (UTC, секунди) |
| 4 | u32 | значення | SpO2 (`spo2`) для типу 2, рівень стресу (`stress`) для типу 3 |
| 8 | u8 | **тип вимірювання** | **2 = SpO2**, **3 = стрес** (обробник кисню відхиляє все, крім 2; обробник стресу все, крім 3). Інші типи, наприклад пульс, не підтверджено |
| 9 | u8 | `res_status` | Код результату вимірювання. Значення кодів не встановлено |
| 10 | u8 | `spo2_confidence` | Достовірність SpO2. Використовується лише для типу 2 |
| 11–19 | | | Не встановлено |

Формати рядків логу, з яких взято назви полів:
- `res_status:%d, spo2:%lu, spo2_confidence:%d, timestamp_utc:%lu`
- `res_status:%d, stress:%lu, timestamp_utc:%lu`

#### 2.3. Інші теми здоров'я

Підтверджено: розміри структур (з таблиці тем):

| Тема | Розмір, байт | Поля |
|---|---|---|
| `daily_measure` | 20 | див. вище |
| `daily_abnormal` | 32 | не розібрано |
| `daily_realtime` | 36 | не розібрано |
| `daily_record` | 36 | не розібрано |
| `daily_report` | 64 | не розібрано |
| `algo_osahs` | 8 | не розібрано |

#### 2.4. Що ще не знаю

- Як разове вимірювання з `daily_measure` потрапляє у файл-звіт для застосунку (формат `report` і `record`, коди типів файлів).
- Значення `res_status` (що означає кожен код).
- Чи є в записі `daily_measure` інші типи (пульс тощо) і їхні номери.
- Реальний вміст файлів `_report_v*`: для цього потрібен дамп `/data/fitness` з годинника або розбір функцій, що їх записують.

---

### Як перевірити

- Номери команд можна перевірити, записавши пакет `type=8, id=3` і подивившись у лозі годинника рядок `request ids count`. Розбір поточним способом без пристрою цього не дає.
- Формат `_bo` швидко підтвердить будь-який файл `<час>_bo` з годинника: розмір має бути 4 + число хвилин сну, а значення в діапазоні 70–100.

---

### Звірка з дампом Mi Fitness (iOS), листопад 2026

Джерело: `DataBase/<uid>/de/<uid>.db` (SQLite), браслет Xiaomi Smart Band 10, `miwear.watch.o66gl`, HW 3.2.7 (з `DEVICE_LOG`).

**Що підтверджено**
- Застосунок зберігає дані вже розібраними в таблицях `spo2`, `heart_rate`, `steps`, `sleep`, `stress`, `calories`, `intensity`, `valid_stand`, `vitality` плюс агрегати `*_day`. Кожен рядок: `sid` (did браслета), `key`, `time` (UTC), `value` (JSON), `zone_offset`, `time_zero`.
- SpO2 (`key=spo2`): `{"spo2":99,"time":...}`, значення 93–99, усі часові мітки кратні 60 с. Найчастіший крок між вимірами 600 с (10 хв, 4775 з 8440). Це узгоджується з форматом «1 байт на хвилину, 0 = немає вимірювання» у файлі `<ts>_bo`, але самого файлу в дампі нема, тому пряма звірка байтів неможлива.
- Разові виміри йдуть окремими ключами: `single_spo2`, `single_heart_rate`, `single_stress`. Це відповідає темі `daily_measure` (типи 2 = SpO2, 3 = стрес).
- Крокові записи: `{"time","steps","distance","calories"}` з кроком 60 с.
- Звіт сну: `bedtime`, `wake_up_time`, `duration`, `sleep_deep_duration`, `sleep_light_duration`, `sleep_rem_duration`, `sleep_awake_duration`, `awake_count`, `avg_hr/min_hr/max_hr`, `items[{start_time,end_time,state}]`, `version`=5. Стани в зразку: 2 і 3 (пара «глибокий/легкий»; точна відповідність не перевірена).

**Чого в дампі немає**
- Таблиці `sleep_hr_Spo2_binary` і `sleep_original_data` порожні, тобто сирих файлів `_bo`/`_hr` немає.
- Немає protobuf-схем, номерів типів WearPacket, кодів `res_status`, формату `report`/`record` файлів. Для цього потрібен APK/dex Android-версії Mi Fitness.
- Застосунок усюди лише зберігає результат; байти від браслета в дампі не лишилися.

---

### Формат блоків HR/SpO2 у звіті сну (з дизасемблювання, функції 0x2c1fb5xx / 0x2c1fbb2c)

Джерело: модуль `ActSleep`. Сирі файли кешу `/data/fitness/cache/sleep/<ts>_hr` і `<ts>_bo`:
- байти 0..3: u32 LE, мітка часу початку;
- далі 1 байт на відлік (довжина = розмір файлу − 4).

При складанні звіту (`<ts>_<id>_report_v<N>`, каталог `/data/fitness/daily`) кожен такий файл вкладається блоком:

| зсув | розмір | зміст |
|---|---|---|
| +0 | u8 | інтервал між відліками, **60** (с) — підтверджено константою 0x3c |
| +1 | u8 | тип ряду (0 = пульс `_hr`, ненульове = `_bo`; точне значення для `_bo` не розшифроване) |
| +2 | u16 LE | кількість байтів даних n |
| +4 | u32 LE | мітка часу початку |
| +8 | n байт | значення, по одному на хвилину |

Це підтверджує «1 байт = 1 хвилина» вже по коду записувача, а не лише по імені файлу. Що саме лежить у байтах `_bo` (відсотки SpO2 чи інший код), з коду не видно; дамп застосунку не суперечить відсоткам (значення 93–99).

Також у файлі є допоміжний кеш `%lu_osahs` (дані алгоритму OSAHS), який дописується до звіту повністю, без перетворення.

Позначки впевненості: розкладка заголовка — висока; семантика байта типу ряду — середня; вміст `_bo` — середня.

---

## Частина 4. Єдина таблиця всіх функцій

### Загальні відомості
- **Пакет:** WearPacket {type, id, payload}. Payload функцій групи 8 — повідомлення `qya` з одним заповненим полем oneof (номер поля = `case`).
- **Дані здоров'я** передаються файлами через MASS: сегмент = u16 номер, u16 всього, дані; необов'язковий CRC32 (4 байти); перші 7 байтів файлу = Data ID. Запит: (8,3/4), підтвердження: (8,5). Див. `vela_protocol_from_app.md`.
- **Налаштування моніторингу** змінюються за схемою «прочитати весь конфіг → змінити поле → записати весь конфіг». Див. `vela_health_settings_fields.md`.
- **SpO2 (перевірено на дампі застосунку):** значення цілі 93–99 %, мітки кратні хвилині, крок найчастіше 10 хв, порожніх значень у базі немає; одиничні вимірювання — ключ `single_spo2`; денний звіт = min/avg/max/останнє/пропуски; запис сну має min/avg/max SpO2.
- **Не розібрано:** `res_status`, сирі байти порожніх значень, формати спортивних записів і звітів, зміст більшості полів поза групою 8 (вимкнено обфускацією).
- Колонка «структура» має номери полів і типи; `int32?` означає, що точний вид цілого невідомий. Обфусковані імена класів залишено як є.

Супутні файли: `vela_health_sync.md`, `vela_sync_types.md`, `vela_sync_protocol_details.md`, `vela_protocol_from_app.md`, `vela_health_settings_fields.md`.

### Таблиця

| тип | група | id | функція | характер | де викликається | структура protobuf | розшифровка полів і примітки |
|---|---|---|---|---|---|---|---|
| 1 | Прив'язка й автентифікація | 0 | Запит стану прив'язки (V1) | читання/запит | WearBinderV1.getBindStatus |  |  |
| 1 | Прив'язка й автентифікація | 1 | Запит даних прив'язки (V1) | читання/запит | WearBinderV1.getBindInfo | пакет.поле 3 → обгортка ab0 case 2 → java/lang/String |  |
| 1 | Прив'язка й автентифікація | 2 | Надсилання результату прив'язки (V1) | запис/дія | WearBinderV1.sendBindResult | пакет.поле 3 → обгортка ab0 case 5 → xc0 {1:string, 2:string, 3:od0 {1:int32/enum?, 2:float, 3:string, 4:int32?, 5:string, 6:string}} |  |
| 1 | Прив'язка й автентифікація | 17 | Запит даних прив'язки (V2) | читання/запит | WearBinderV2.getBindInfo; WearOSBinderV2.getBindInfo | пакет.поле 3 → обгортка ab0 case 11 → dd0 {1:bool, 2:bytes, 3:string, 4:int32?} |  |
| 1 | Прив'язка й автентифікація | 18 | Крок автентифікації V2 (локальна/PSK) | змішано | LocalWearBinderV2.l; PSKWearBinderV2.K | пакет.поле 3 → обгортка ab0 case 17 → yb0 {1:string, 2:bytes} |  |
| 1 | Прив'язка й автентифікація | 19 | Крок автентифікації V2 (локальна/PSK) | змішано | LocalWearBinderV2.n; PSKWearBinderV2.G | пакет.поле 3 → обгортка ab0 case 19 → vb0 {1:bytes, 2:bytes} |  |
| 1 | Прив'язка й автентифікація | 25 | Крок автентифікації V2 (локальна/PSK) | змішано | LocalWearBinderV2.m; PSKWearBinderV2.F | пакет.поле 3 → обгортка ab0 case 29 → ad0 {1:bytes} |  |
| 1 | Прив'язка й автентифікація | 29 | Повторне надсилання токена облікового запису на пристрій | змішано | PassTokenDataHandler.replayDevicePassToken | пакет.поле 3 → обгортка ab0 case 35 → ud0 {1:int64, 2:string} |  |
| 1 | Прив'язка й автентифікація | 30 | Сповіщення про зміну стану входу в обліковий запис | змішано | PassTokenDataHandler.notifyLoginStatusChanged | пакет.поле 3 → обгортка ab0 case 36 → wd0 {1:int32?} |  |
| 1 | Прив'язка й автентифікація | 31 | Оновлення переліку можливостей (capabilities), зокрема після встановлення застосунку | запис/дія | DeviceSettingHelperImpl.updateCapabilities; PackageInstalledReceiver.onReceive | пакет.поле 3 → обгортка ab0 case 37 → nd0 {1:int32?} |  |
| 2 | Система й налаштування пристрою | 0 | Відв'язування пристрою | змішано | DeviceBindManager.unbind | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 1 | Читання батареї / стану заряду | читання/запит | AccessoryDeviceStatusView.readBattery; BatterySyncer.syncData; DeviceBasicStatusDataHandler.syncBattery |  |  |
| 2 | Система й налаштування пристрою | 2 | Читання інформації про пристрій (модель, версія) | читання/запит | BluetoothDeviceModel.readWatchInfo; DeviceModelClient.readBleWatchInfo; FaceBleInfoViewModel.checkDeviceVersion |  |  |
| 2 | Система й налаштування пристрою | 3 | Синхронізація часу | запис/дія | BlueToothSender.syncTime; TimeSyncer.syncData | пакет.поле 4 → обгортка sir case 4 → vir {1:nt4 {1:int32?, 2:int32?, 3:int32?}, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:xt4 {1:int?, 2:int?, 3:string, 4:string}, 4:bool} |  |
| 2 | Система й налаштування пристрою | 4 | Примусове оновлення | змішано | DeviceSender.notifyForceUpgrade; EcoDeviceSender.notifyForceUpgrade | пакет.поле 4 → обгортка sir case 6 → rhr {1:bool, 2:string} | rhr {1: bool примусове оновлення, 2: рядок версії}. Браслет відкриває сторінку reminder_page_force_ota. Прошивку перевіряє сам браслет (підпис пакета). |
| 2 | Система й налаштування пристрою | 5 | Підготовка до OTA | запис/дія | DeviceSender.prepareOta; EcoDeviceSender.prepareOta | пакет.поле 4 → обгортка sir case 16 → hir {1:bool, 2:int32/enum?, 3:string, 4:string, 5:string, 6:string, 7:int32?, 8:int32?} | hir {1 bool, 2 int, 3–6 рядки, 7–8 int}: підготовка передачі OTA. Зміст рядків не розшифровано. |
| 2 | Система й налаштування пристрою | 6 | Мова Bluetooth-пристрою | запис/дія | DeviceSettingsSyncer.syncBluetoothLanguage | пакет.поле 4 → обгортка sir case 20 → xhr {1:string} |  |
| 2 | Система й налаштування пристрою | 7 | Читання стану HID (віддалена камера/керування) | читання/запит | PhotoSetViewModel.getHIDStatus |  |  |
| 2 | Система й налаштування пристрою | 8 | Запис стану HID | запис/дія | PhotoSetViewModel.setHIDStatus | пакет.поле 4 → обгортка sir case 15 → thr {1:bool} |  |
| 2 | Система й налаштування пристрою | 9 | Стан пароля/PIN (розблокування, гаманець) | читання/запит | IWearableExternalImp.checkPwdStatus; UnWearSettingViewModel.getUnWearSettings; XmsManageDeviceWalletService.queryPinState |  |  |
| 2 | Система й налаштування пристрою | 10 | Читання нічного режиму | читання/запит | NightModeSetViewModel.getBleSetting |  |  |
| 2 | Система й налаштування пристрою | 11 | Запис нічного режиму | запис/дія | NightModeSetViewModel.syncBle | пакет.поле 4 → обгортка sir case 23 → cir {1:int32/enum?, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}} |  |
| 2 | Система й налаштування пристрою | 14 | Читання режиму сповіщень/носіння/живлення | читання/запит | BlueToothSender.getNotificationSetBySystemSetting; DeviceModelExtKt.getDeviceWearMode; DevicePowerModeManagerImpl.getPowerModeFromDevice | пакет.поле 4 → обгортка sir case 34 → uir$j {1:int32?} |  |
| 2 | Система й налаштування пристрою | 15 | Запис режиму сповіщень/носіння/налаштувань оновлення | запис/дія | BlueToothSender.setNotificationSetBySystemSetting; DeviceModelExtKt.setDeviceWearMode; DeviceSender.setUpgradeSetting | пакет.поле 4 → обгортка sir case 35 → uir {1:uir$h {1:int32/enum?, 2:int32/enum?, 3:int32/enum?, 4:int32/enum?}, 2:uir$b {1:bool}, 3:uir$k {1:int32/enum?, 2:uir$k$a {1:int32/enum?, 2:int64}}, 4:uir$c {1:bool}, 5:uir$f {1:int32?, 2:int32?, 3:int32/enum?}, 6:uir$a {1:bool, 2:bool, 3:bool, 4:int32?, 5:int32?, 6:int32/enum?, 7:int32/enum?}, 7:uir$g {1:int32?, 2:int32?, 3:bool, 4:int32?, 5:int32?, 6:int32?, 7:int32?, 8:int32?, 9:int32?, 10:int32?, 11:int32?, 12:int32?, 13:int32?, 14:int32?, 15:int32?, 16:int32?, 17:int32?, 18:int32?, 19:int32?, 20:int32?}, 8:uir$e {1:bool, 2:bool, 3:bool, 4:int32?, 5:int32?}, 9:uir$i {1:bool, 2:uir$i$a {1:bool, 2:bool}}, 10:uir$d {1:uir$d$c {1:int32?, 2:int32?, 3:int32?, 4:int32?, 5:int32?, 6:int32?, 7:int32?, 8:int32?}, 2:uir$d$a {1:int32?, 2:int32?}, 3:uir$d$b {1:bool}}} | uir: вкладені налаштування оновлення (uir$h 4 числа, uir$b bool, uir$k ...). Зміст полів не розшифровано. |
| 2 | Система й налаштування пристрою | 17 | Зупинка сигналу «знайти телефон» | запис/дія | FindPhoneHelperImpl.sendStopEvent2Device | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 18 | Знайти пристрій (старт/стоп) | запис/дія | DeviceModelExtKt.findDevice; DeviceSettingsXmsImpl.startFindDevice; DeviceSettingsXmsImpl.stopFindDevice | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 19 | Читання авторизованого розблокування | читання/запит | AuthorizeUnlockViewModel$getBleSwitch$2.invokeSuspend; DeviceModelExtKt.getAuthorizeUnlock |  |  |
| 2 | Система й налаштування пристрою | 20 | Запис авторизованого розблокування | запис/дія | AuthorizeUnlockViewModel$setBleSwitch$2.invokeSuspend; DeviceModelExtKt.setAuthorizeUnlock | пакет.поле 4 → обгортка sir case 22 → fhr {1:int32/enum?, 2:bool} |  |
| 2 | Система й налаштування пристрою | 21 | Увімкнення блокування при знятті | запис/дія | SetUnWearPwdViewModel$setUnWearEnable$1$1$1.invokeSuspend; UnWearSettingViewModel.setUnWearEnable | пакет.поле 4 → обгортка sir case 19 → yhr {1:int32/enum?, 2:string, 3:bool} |  |
| 2 | Система й налаштування пристрою | 22 | Читання тихого режиму з пристрою | читання/запит | DeviceModelExtKt.loadQuietModeFromDevice |  |  |
| 2 | Система й налаштування пристрою | 23 | Запис тихого режиму («Не турбувати») на пристрій | запис/дія | DeviceModelExtKt.syncQuietModeToDevice; ZenUtils$postSyncZenMode$2.invokeSuspend | пакет.поле 4 → обгортка sir case 11 → xir {1:int32/enum?, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 4:int32?, 5:int32?} |  |
| 2 | Система й налаштування пристрою | 24 | Читання налаштування вмикання екрана жестом | читання/запит | ScreenWakeForBleViewModel.getWristScreenInfo |  |  |
| 2 | Система й налаштування пристрою | 25 | Запис налаштування вмикання екрана жестом | запис/дія | ScreenWakeForBleViewModel.setWristScreenInfo | пакет.поле 4 → обгортка sir case 7 → mjr {1:int32/enum?, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 4:int32/enum?} |  |
| 2 | Система й налаштування пристрою | 27 | Запис віджета прямої картки | запис/дія | DirectCardViewModel.setWidget | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 28 | Читання налаштування віджета прямої картки | читання/запит | DirectCardViewModel.getWidgetSetting |  |  |
| 2 | Система й налаштування пристрою | 29 | Читання списку застосунків | читання/запит | AppSortViewModel.getAppList |  |  |
| 2 | Система й налаштування пристрою | 30 | Запис порядку застосунків | запис/дія | AppSortViewModel.setAppSort | пакет.поле 4 → обгортка sir case 10 → dhr$a {1:dhr[] {1:string, 2:string, 3:bool, 4:bool, 5:bool, 6:bool}} |  |
| 2 | Система й налаштування пристрою | 31 | Читання розкладки застосунків | читання/запит | AppLayoutSettingViewModel.getAppLayout; AppLayoutSettingViewModel.getWatchAppLayoutSetting |  |  |
| 2 | Система й налаштування пристрою | 32 | Запис кнопки (нижньої) швидкого запуску | запис/дія | BleShortcutViewModel.setDownButton | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 35 | Читання налаштувань кнопок швидкого запуску | читання/запит | BleShortcutViewModel.loadData |  |  |
| 2 | Система й налаштування пристрою | 38 | Читання списку підтримуваних швидких дій | читання/запит | BleShortcutViewModel.getSupportShortcutList |  |  |
| 2 | Система й налаштування пристрою | 39 | Читання списку видів спорту | читання/запит | SportSortViewModel.loadSportSortItem; WidgetGroupManager.loadSportListFromDevice |  |  |
| 2 | Система й налаштування пристрою | 40 | Запис порядку видів спорту | запис/дія | SportSortViewModel.setSportSortItem | пакет.поле 4 → обгортка sir case 14 → qir$a {1:qir[] {1:int32/enum?, 2:bool}, 2:int32/enum?} |  |
| 2 | Система й налаштування пристрою | 41 | Запис розкладки застосунків | запис/дія | AppLayoutSettingViewModel.setAppLayout | пакет.поле 4 → обгортка sir case 18 → ehr {1:int32/enum?, 2:int32?} |  |
| 2 | Система й налаштування пристрою | 44 | Синхронізація персоналізації, країни, режиму без звуку | запис/дія | IndividuationManager.syncIndividuation; MainActivity.countryChangeListener; PhoneMuteManager.syncBluetoothMuteMode | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 46 | Читання режимів вібрації та статистики | читання/запит | DeviceSettingHelperImpl.checkAndReportVibrationStats; VibrateModeAddViewModel$isNameHas$1$1.invokeSuspend; VibrateModeListViewModel$loadBLEModeSettingList$1$1.invokeSuspend |  |  |
| 2 | Система й налаштування пристрою | 47 | Запис режиму вібрації за замовчуванням | запис/дія | VibrateModeListViewModel.setBleDefault; VibrateModeSetViewModel$setBleVibrate$1$1.invokeSuspend; VibrateModeSetViewModel.setBleDefault | пакет.поле 4 → обгортка sir case 39 → cjr {1:int32/enum?, 2:int32?, 3:int32?} |  |
| 2 | Система й налаштування пристрою | 51 | Читання списку груп віджетів | читання/запит | WidgetGroupManager.loadWidgetGroupList |  |  |
| 2 | Система й налаштування пристрою | 52 | Запис списку груп віджетів | запис/дія | WidgetGroupManager.setWidgetGroupListToDevice | пакет.поле 4 → обгортка sir case 28 → jjr$b {1:jjr[] {1:int32?, 2:int32/enum?, 3:kjr[] {1:int32/enum?, 2:int32?, 3:int32?, 4:string, 5:int32/enum?, 6:string, 7:string, 8:int32?}}, 2:bool, 3:jjr$a {1:int32?, 2:int32?, 3:int32?}} |  |
| 2 | Система й налаштування пристрою | 53 | Читання підтримуваних віджетів v2 | читання/запит | WidgetGroupManager.getWidgetV2SupportedList |  |  |
| 2 | Система й налаштування пристрою | 56 | Додавання конфігурації Wi-Fi | запис/дія | DeviceModelExtKt.addWifiConfig | пакет.поле 4 → обгортка sir case 32 → gjr {1:gjr$a {1:string, 2:int32/enum?, 3:int32/enum?}, 2:java/lang/Object, 3:java/lang/Object, 4:java/lang/Object} |  |
| 2 | Система й налаштування пристрою | 58 | Додавання власного режиму вібрації | змішано | VibrateModeAddViewModel$addBleVibrate$1$1.invokeSuspend | пакет.поле 4 → обгортка sir case 40 → zir {1:int32?, 2:string, 3:ajr$a[] {1:bool, 2:int32?, 3:int32?}, 4:int32/enum?} |  |
| 2 | Система й налаштування пристрою | 59 | Тест вібрації | змішано | VibrateModeAddViewModel$testBleVibrate$1$1.invokeSuspend | пакет.поле 4 → обгортка sir case 41 → ajr {1:ajr$a[] {1:bool, 2:int32?, 3:int32?}, 2:cjr {1:int32/enum?, 2:int32?, 3:int32?}} |  |
| 2 | Система й налаштування пристрою | 60 | Перейменування режиму вібрації | змішано | VibrateModeSetViewModel$renameBleVibrate$1$1.invokeSuspend | пакет.поле 4 → обгортка sir case 40 → zir {1:int32?, 2:string, 3:ajr$a[] {1:bool, 2:int32?, 3:int32?}, 4:int32/enum?} |  |
| 2 | Система й налаштування пристрою | 61 | Видалення режиму вібрації | змішано | VibrateModeSetViewModel$removeBleVibrate$1$1.invokeSuspend | пакет.поле 4 → обгортка sir case 42 → zir$a {1:int32?[]} |  |
| 2 | Система й налаштування пристрою | 62 | Читання обсягу сховища пристрою | змішано | AudioRecordViewModel$getDeviceStorageInfo$1.invokeSuspend; MusicSettingsViewModel$getDeviceStorageInfo$1.invokeSuspend |  |  |
| 2 | Система й налаштування пристрою | 63 | Повідомлення про підключення нового телефона | запис/дія | ConnectNewPhoneViewModel.sendConnectNewPhone2Device |  |  |
| 2 | Система й налаштування пристрою | 64 | Повідомлення про відсутність дозволу | змішано | ZenUtils$postDeviceNoPermission$2.invokeSuspend | пакет.поле 4 → обгортка sir case 45 → eir {1:int32?} |  |
| 2 | Система й налаштування пристрою | 65 | Читання налаштувань AOD | змішано | AODSettingViewModel$getAODSetting$1$1.invokeSuspend |  |  |
| 2 | Система й налаштування пристрою | 66 | Запис налаштувань AOD | змішано | AODSettingViewModel$updateAODSetting$1$1.invokeSuspend | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 67 | Запит режиму низької затримки (для циферблата) | читання/запит | FaceLowLatencyRequester.requestLowLatency | пакет.поле 4 → обгортка sir case 46 → zhr {1:int32?} |  |
| 2 | Система й налаштування пристрою | 78 | Запит стану зарядки/батареї | читання/запит | DeviceModelExtKt.queryStatus; SelfCheckBatteryViewModel.checkWatchChargingStatus |  |  |
| 2 | Система й налаштування пристрою | 80 | Вивантаження журналів і CSV з пристрою | запис/дія | GetDeviceCSVFiles$sendUploadCsvFilesToApp$1.invokeSuspend; GetDeviceLog.sendUploadUrlToWatch; GetDeviceLog.syncLogFromBleDevice | пакет.поле 4 → обгортка sir case 50 → nir {1:int32/enum?, 2:string, 3:nir$a[] {1:int32?, 2:string}} |  |
| 2 | Система й налаштування пристрою | 83 | Читання віджетів v3 | читання/запит | WidgetGroupManager.loadWidgetV3 |  |  |
| 2 | Система й налаштування пристрою | 84 | Запис віджетів v3 | запис/дія | WidgetGroupManager.setWidgetV3 | пакет.поле 4 → обгортка sir case 53 → ljr {1:ljr$a[] {1:int32?, 2:string}, 2:int32?, 3:int32?} |  |
| 2 | Система й налаштування пристрою | 85 | Читання підтримуваних віджетів v3 | читання/запит | WidgetGroupManager.getWidgetV3SupportedList |  |  |
| 2 | Система й налаштування пристрою | 88 | Увімкнення точки доступу Wi-Fi | запис/дія | WifiComponent.enableApResult; WifiComponent.sendEnableAp | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 90 | Читання статусу OTA | читання/запит | DeviceSender.getOtaStatus |  | Читання статусу OTA. |
| 2 | Система й налаштування пристрою | 92 | Синхронізація стану мережі телефона | запис/дія | DeviceSettingsSyncHelperImpl.syncPhoneNetState2Device | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 99 | Увімкнення Wi-Fi GC | змішано | WifiComponent.enableGC | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 103 | Зупинка вібрації | змішано | VibrateModeAddViewModel$stopVibrate$1.invokeSuspend; VibrateModeSetViewModel$stopVibrate$1.invokeSuspend |  |  |
| 2 | Система й налаштування пристрою | 105 | Читання налаштувань доступності | читання/запит | WearOSAccessibleViewModel.loadAccessibilityData |  |  |
| 2 | Система й налаштування пристрою | 106 | Запис налаштувань доступності | запис/дія | WearOSAccessibleViewModel.sendAccesssibilitySet | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 108 | Запит знімка екрана | читання/запит | WatchScreenshotHelper.requestWatchScreenShot |  |  |
| 2 | Система й налаштування пристрою | 109 | Читання правил Zen-режиму | читання/запит | ZenModeSyncHelper.getDeviceZenRules |  |  |
| 2 | Система й налаштування пристрою | 110 | Запис правил Zen-режиму | запис/дія | ZenModeSyncHelper.syncZenRule | пакет.поле 4 → обгортка sir case None |  |
| 2 | Система й налаштування пристрою | 111 | Надсилання бітової карти функцій (A/B) | запис/дія | ABTestSyncer.sendFuncBitmap2Device | пакет.поле 4 → обгортка sir case 72 → ahr {1:int64, 2:int64} |  |
| 2 | Система й налаштування пристрою | 113 | Синхронізація стану дозволів | запис/дія | GlobalDialogManager.syncPermissionState; WatchScreenshotHelper.syncPermissionState | пакет.поле 4 → обгортка sir case 74 → eir$a {1:eir$b[] {1:int32/enum?, 2:int32?}} |  |
| 2 | Система й налаштування пристрою | 114 | Повідомлення про переповнення сховища прошивки | змішано | NormalFileSave.notifyFirmwareStorageFull | пакет.поле 4 → обгортка sir case None |  |
| 4 | Циферблати | 0 | Синхронізація локальних циферблатів | запис/дія | FaceHelperImpl.syncLocalFace; FaceSyncerImpl.syncBleFace | пакет.поле 6 → обгортка ayt case 16 → eyt$b {1:int32?} |  |
| 4 | Циферблати | 1 | Встановити поточний циферблат | запис/дія | FaceBleInfoViewModel.setFaceId; FaceDesignerViewModel.setFace; FaceEditViewModel.setFaceId | пакет.поле 6 → обгортка ayt case 2 → java/lang/String |  |
| 4 | Циферблати | 2 | Видалити циферблат | запис/дія | FaceBleInfoViewModel.deleteFace; FaceEditViewModel.deleteFace; FaceHelperImpl.removeUnavailableFacesByGroup | пакет.поле 6 → обгортка ayt case 2 → java/lang/String |  |
| 4 | Циферблати | 3 | Видалити фото циферблата (Wear OS) | запис/дія | FaceWearOsInfoViewModel.removeFacePhoto | пакет.поле 6 → обгортка ayt case 3 → java/lang/String |  |
| 4 | Циферблати | 4 | Попереднє встановлення циферблата | змішано | FaceInstallBleImpl.preInstall | пакет.поле 6 → обгортка ayt case 6 → yxt {1:string, 2:int32?, 3:int64, 4:int32?, 5:yxt$a {1:string, 2:string, 3:int32?}} |  |
| 4 | Циферблати | 7 | Читання поточного циферблата | читання/запит | FaceEditViewModel.getCurrentFace; FaceHelperImpl.getCurrentFace; FaceSyncerImpl.syncDataInner |  |  |
| 4 | Циферблати | 10 | Читання списку функцій циферблата | читання/запит | FaceFunView.getDataList |  |  |
| 4 | Циферблати | 11 | Запит редагування циферблата | читання/запит | AFlashWatchFaceManager.createEditRequestPacket; FaceBleInfoViewModel.requestEdit; FaceEditViewModel.requestEdit | пакет.поле 6 → обгортка ayt case 12 → uxt {1:string, 2:bool, 3:string, 4:string, 5:int32?, 6:string, 7:int32/enum?[], 8:string[], 9:int32?[], 10:string[], 11:bool, 12:gyt[] {1:string, 2:string, 3:int32?}, 13:bytes, 14:int32?, 15:cyt$b {1:cyt$a[] {1:string, 2:int32?, 3:cyt, 4:cyt, 5:int32?}, 2:int32?}, 16:fyt {1:fyt$a$a {1:fyt$a[]}, 2:string, 3:int32?}, 17:int32?, 18:int32?[], 19:int32?} |  |
| 4 | Циферблати | 14 | Читання вказаного циферблата | читання/запит | FaceHelperImpl.getSpecifiedFace | пакет.поле 6 → обгортка ayt case 2 → java/lang/String |  |
| 5 | NFC, картки, гаманець | 21 | Читання конфігурації автоперемикання карток | змішано | AutoSwitchCardViewModel$loadConfig$1$1.invokeSuspend |  |  |
| 5 | NFC, картки, гаманець | 22 | Запис списку AID карток | змішано | AutoSwitchCardViewModel$setAidList$1$1.invokeSuspend | пакет.поле 7 → обгортка gri case None |  |
| 5 | NFC, картки, гаманець | 24 | Підготовка обкладинки Mastercard | змішано | MastercardCoverManager$sendPrepare$2.invokeSuspend | пакет.поле 7 → обгортка gri case None |  |
| 7 | Сповіщення й дзвінки | 0 | Додавання сповіщень на пристрій | запис/дія | BlueToothSender.addNotifications; DeviceModelExtKt.addNotifications; FaceHelperImpl.sendNotificationsToDevice | пакет.поле 9 → обгортка dxi case 3 → exi$f {1:exi[] {1:string, 2:string, 3:string, 4:string, 5:string, 6:string, 7:int32?, 8:int32/enum?, 9:string, 10:string, 11:bool, 12:string, 13:bool, 14:exi$b {1:int32?, 2:exi$l, 3:exi$l, 4:exi$l, 5:exi$j, 6:bool, 7:int32?}, 15:exi$c {1:int32?, 2:string, 3:exi$e, 4:exi$e, 5:exi$j, 6:bool, 7:int32?}, 16:bool, 17:exi$a[] {1:string, 2:string, 3:bool, 4:exi$k[]}, 18:exi$h {1:exi$i, 2:bool, 3:string, 4:exi$g[]}, 19:exi$d {1:string, 2:bool, 3:int32?}}} |  |
| 7 | Сповіщення й дзвінки | 1 | Видалення сповіщень, пропущені дзвінки | запис/дія | BleNotifyModel.missPhoneCall; BlueToothSender.removeNotifications | пакет.поле 9 → обгортка dxi case 4 → fxi$a {1:fxi[] {1:int32?, 2:string, 3:string, 4:string}} |  |
| 7 | Сповіщення й дзвінки | 5 | Налагоджувальний пакет приглушення вхідного дзвінка | запис/дія | CallServiceRegister.sendIncomingCallMuteDebugPacket |  |  |
| 7 | Сповіщення й дзвінки | 6 | Читання «авто-екран при сповіщенні» | читання/запит | BlueToothSender.getEnableAutoScreen |  |  |
| 7 | Сповіщення й дзвінки | 7 | Запис «авто-екран при сповіщенні» | запис/дія | BlueToothSender.setEnableAutoScreen | пакет.поле 9 → обгортка dxi case None |  |
| 7 | Сповіщення й дзвінки | 14 | Результат відповіді на SMS / швидка відповідь | запис/дія | BleNotifyModel.sendSmsSendResult; NotifyComponent.sendQuickReplyResult | пакет.поле 9 → обгортка dxi case None |  |
| 7 | Сповіщення й дзвінки | 15 | Надсилання іконок застосунків для сповіщень | запис/дія | ApplicationIconSender$IconSendTask.prepareSendIcon | пакет.поле 9 → обгортка dxi case 14 → gxi {1:string, 2:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 0 | Профіль користувача на спортивний пристрій; оновлення звіту сегмента сну | запис/дія | SleepEfficiencyHolder.updateSleepSegmentReport; UserInfoConfigUtil.syncUserInfoToSportDevice | пакет.поле 10 → обгортка qya case 1 → y1b {1:int32?, 2:float, 3:int32?, 4:int32/enum?, 5:int32?, 6:int32?, 7:int32?, 8:float, 9:int32?, 10:int32?, 11:int32?, 12:int32?, 13:int32?, 14:int32?, 15:int32?, 16:string, 17:int32?, 18:int32?, 19:int32?, 20:y1b$a {1:string, 2:string, 3:int32?}, 21:string, 22:string, 23:string, 24:int32?, 25:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 1 | Список ID за сьогодні | читання/запит | FitnessWearPbImpl.getTodayFitnessIds | пакет.поле 10 → обгортка qya case 5 → r1b {1:int32?} | Відповідь: список 7-байтових Data ID за сьогодні. Формат ID: u32 час (LE), i8 пояс (одиниці по 15 хв), u8 версія, байт 6: біт7 = тип (0 добовий / 1 спорт), біти2–6 = підтип, біти0–1 = вид файлу (0 запис, 1 звіт, 2 GPS, 3 recover-rate). Деталі: vela_protocol_from_app.md §2. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 2 | Список ID за історію | читання/запит | FitnessWearPbImpl.getHistoryFitnessIds |  | Те саме, але за історію. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 3 | Запит кількох ID (не виявлено прямою константою, відомо з гілки requestFitnessIds) | читання/запит | FitnessWearPbImpl.requestFitnessIds (гілка для кількох ID) | пакет.поле 10 → обгортка qya case 2 → bytes | Пакетний запит файлів: payload = N×7 байтів (Data ID). Файли приходять через MASS. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 4 | Запит одного ID | читання/запит | FitnessWearPbImpl.requestFitnessIds | пакет.поле 10 → обгортка qya case 3 → bytes | Запит одного файлу: payload = 7 байтів Data ID. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 5 | Підтвердження ID | змішано | FitnessWearPbImpl.confirmFitnessId | пакет.поле 10 → обгортка qya case 3 → bytes | Підтвердження, що файл прийнято: 7 байтів Data ID. Після нього браслет вважає дані доставленими. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 6 | Список офлайн-звітів тренажерного залу | читання/запит | GymDeviceModel.checkGymOfflineReport; SportGymSender.getSportReportList |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 8 | Читання налаштування SpO2 (цілодобовий режим) | читання/запит | BleSpo2SettingViewModel.loadBloodOxygenConfig; ResearchCommandPb.requestDeviceAllDaySpo2Switch |  | Відповідь має ту саму структуру zxa, що в (8,9). Поле 1 = лише читання (чи підтримується цілодобовий режим). |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 9 | Запис налаштування SpO2 | запис/дія | BleSpo2SettingViewModel.setBloodOxygenConfig | пакет.поле 10 → обгортка qya case 7 → zxa {1:bool, 2:int32/enum?, 3:int32?, 4:g2b {1:bool, 2:int32?}} | zxa: 1 bool = підтримка цілодобового режиму (лише читання); 2 = режим (0 вимк., 1 базовий, 2 цілодобово); 3 = період, хв (10 або 30); 4 = g2b {1 сповіщення про низький SpO2 вкл., 2 поріг 80/85/90 %}. Застосунок читає, змінює одне поле й надсилає весь конфіг назад. Докладно: vela_health_settings_fields.md. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 10 | Читання моніторингу пульсу, допомоги сну | читання/запит | BleHrSettingViewModel.loadHeartRateSettingConfig; BleSleepSettingViewModel.loadAssistSleepSwitch; CurseMainVM.getHrMonitor |  | Відповідь має ту саму структуру jza, що в (8,11). Поля підтримки (5, 7, 9, 11) заповнює браслет. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 11 | Запис моніторингу пульсу, допомоги сну, дихання уві сні | запис/дія | BleHrSettingViewModel.setHeartRateSettingConfig; BleSleepSettingViewModel.setAssistSleepSwitch; BleSleepSettingViewModel.setSleepBreathSwitch | пакет.поле 10 → обгортка qya case 8 → jza {1:int32/enum?, 2:int32?, 3:bool, 4:int32?, 5:jza$a {1:bool}, 6:g2b {1:bool, 2:int32?}, 7:bool, 8:g2b {1:bool, 2:int32?}, 9:int32/enum?, 10:int32/enum?, 11:int32/enum?} | jza: 1 = авто-частота (1) чи інтервал; 2 = інтервал, хв (1/5/10/30; 0 лише якщо поле 7); 3 = сповіщення про високий пульс; 4 = поріг 100–150 крок 10; 5 = {1 допомога сну вкл.} (наявність = підтримка); 6 = g2b пульс при тренуванні (поріг 160–200); 7 = підтримка інтервалу 0 (лише читання); 8 = g2b низький пульс (поріг 40–50 крок 5); 9 = дихання уві сні (0 нема, 1 вкл., 2 вимк.); 10 = здоров'я серця (1 вимк., 2 вкл.); 11 = пульс уві сні (0 нема, 1 вкл., 2 вимк.). |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 12 | Читання нагадування про сидіння | читання/запит | Sedentary2ViewModel.getBleSedentaryInfo |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 13 | Запис нагадування про сидіння | запис/дія | Sedentary2ViewModel.setBleSedentaryInfo | пакет.поле 10 → обгортка qya case 9 → s0b {1:bool, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 4:bool, 5:int32/enum?, 6:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 7:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 14 | Читання моніторингу стресу | читання/запит | BlePressureSettingViewModel.loadPressureSwitch; SleepSettingRepository.loadBleAssistPressureSwitch |  | Читання стресу: у відповіді c0b {1 bool цілодобовий моніторинг, 2 g2b сповіщення про високий стрес}. |
| 8 | Здоров'я, спорт, дослідження | 15 | Запис моніторингу стресу (цілодобово, сповіщення про високий стрес) | запис/дія | BlePressureSettingViewModel.setPressureSwitch; setHighPressureNoticeSwitch | пакет.поле 10 → обгортка qya case 10 → c0b {1:bool, 2:g2b {1:bool, 2:int32?}} | Запис стресу: c0b {1: bool цілодобовий моніторинг стресу, 2: g2b {1: bool сповіщення про високий стрес, 2: значення (в UI не змінюється)}}. Поле qya = 10. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 17 | Запис нагадування про вимірювання тиску | змішано | BloodPressureRemindDeviceHelper$updateBloodPressureMeasureRemindDataToDevice$1$1.invokeSuspend | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 18 | Читання нагадування про ЕКГ | змішано | ECGMeasureRemindViewModel$getRemindDataFromDevice$2.invokeSuspend |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 19 | Запис нагадування про ЕКГ | змішано | ECGMeasureRemindSyncHelper$updateRemindDataToDevice$1$1.invokeSuspend; ECGMeasureRemindViewModel$updateRemindDataToDevice$3.invokeSuspend | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 20 | Синхронізація записів для прогнозу циклу | запис/дія | CurseManager.syncProtoRecordForDeviceSupportPredict |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 21 | Читання нагадування про активність (vitality) | читання/запит | UserGuideViewModel.getVitalityReminder |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 22 | Запис нагадування про активність (vitality) | запис/дія | UserGuideViewModel.setVitalityReminder | пакет.поле 10 → обгортка qya case 13 → f2b {1:bool, 2:bool} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 26 | Запит на спорт з телефона | запис/дія | SportSecondaryDisplayState.sendPhoneSportRequest | пакет.поле 10 → обгортка qya case 20 → h1b {1:int32?, 2:xt4 {1:int?, 2:int?, 3:string, 4:string}, 3:int32/enum?, 4:int32/enum?, 5:bytes, 6:int32?, 7:p1b[] {1:int32/enum?, 2:int32?}, 8:a1b {1:int32?, 2:int64, 3:string}, 9:int32/enum?, 10:int32/enum?, 11:c1b {1:int32?, 2:int32?, 3:float, 4:float, 5:int32?, 6:int32?, 7:int32?, 8:int32/enum?, 9:int32?, 10:int32?, 11:int32?, 12:int32?, 13:int32?, 14:int32?, 15:int32?, 16:int32?, 17:int32?, 18:int32?, 19:int32?, 20:int32?, 21:int32?, 22:int32?, 23:int32?, 24:int32?, 25:int32?, 26:int32?}, 12:bool, 13:u1b {1:int32?, 2:int64, 3:u1b$b[] {1:int32?, 2:u1b$a[]}}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 29 | Запит стану тренування | читання/запит | DeviceModelExtKt.isDeviceSporting; DeviceModelExtKt.syncDeviceSportStatus; JustDanceControlSender.checkSportDoing | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 30 | Попередній запит спорту з телефона | запис/дія | DeviceModelExtKt.sendPhoneSportPreRequest | пакет.поле 10 → обгортка qya case 25 → d1b {1:int32/enum?, 2:int32?, 3:int32/enum?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 35 | Читання нагадування про активність | змішано | VitalityViewModel$getActivityReminderByDevice$1$1.invokeSuspend |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 36 | Запис нагадування про активність | змішано | VitalityViewModel$setActivityReminder$1$1.invokeSuspend | пакет.поле 10 → обгортка qya case 14 → uxa {1:bool, 2:bool} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 38 | Запис загальних даних циклу | змішано | CurseDeviceSyncExtKt.curseSetBleTotalRecord | пакет.поле 10 → обгортка qya case 34 → p2b {1:bool, 2:bool, 3:p2b$b$a {1:p2b$b[] {1:int32/enum?, 2:int32?}}, 4:p2b$a$a {1:int32?, 2:xt4 {1:int?, 2:int?, 3:string, 4:string}, 3:p2b$a[] {1:int32/enum?, 2:bool}, 4:int32?, 5:int32?, 6:int32?, 7:int32/enum?}, 5:int32?, 6:int32?, 7:int32?, 8:p2b$c$a {1:p2b$c[] {1:int32?, 2:int32?, 3:int32?, 4:bool, 5:int32?}}, 9:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 39 | Запис прогнозу циклу | змішано | CurseDeviceSyncExtKt.curseSetBlePredict | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 40 | Запис налаштувань сповіщень циклу | змішано | CurseDeviceSyncExtKt.curseBleNotifyEnable; CurseDeviceSyncExtKt.curseSetNotify | пакет.поле 10 → обгортка qya case 36 → p2b$b$a {1:p2b$b[] {1:int32/enum?, 2:int32?}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 41 | Запис даних сну назад на пристрій | запис/дія | SleepSegmentUtils.writeBackSleepToDevice | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 42 | Читання підтримуваних цілей | запис/дія | GoalConfigSupport.updateSupportTarget; SetGoalPageManager.goFirstGuidPageFromRaindow; SetGoalPageManager.updateSupportTarget |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 43 | Запис поточної цілі | запис/дія | GoalConfigSupport.setCurrentTarget | пакет.поле 10 → обгортка qya case 38 → eza$a {1:eza[] {1:int32/enum?}, 2:eza[] {1:int32/enum?}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 45 | Старт вимірювання пульсу | запис/дія | DeviceModelExtKt.startDeviceHr |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 46 | Стоп вимірювання пульсу | запис/дія | DeviceModelExtKt.stopDeviceHr |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 51 | Надсилання даних vitality на пристрій | запис/дія | MiVitaliyDataSender.sendToWear | пакет.поле 10 → обгортка qya case 43 → c2b {1:int32?, 2:a2b[] {1:int32/enum?, 2:int32?, 3:int32?, 4:int32?[]}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 52 | Запис найкращих спортивних результатів | змішано | SportConfigProvider$setBestSportData$1.invokeSuspend | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 54 | Читання активації ЕКГ | читання/запит | EcgActivationCall.getWearEcgActivation |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 55 | Запис активації ЕКГ | запис/дія | EcgActivationCall.setWearEcgActivation |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 57 | Читання треків на пристрої | читання/запит | TrackPushBleImpl.getTrackOnDevice |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 58 | Попереднє встановлення треку | змішано | TrackPushBleImpl.preInstall | пакет.поле 10 → обгортка qya case 48 → nza$a {1:nza {1:string, 2:string, 3:int32?}, 2:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 60 | Видалення треку | запис/дія | TrackPushBleImpl.deleteTrackOnDevice | пакет.поле 10 → обгортка qya case 56 → nza$e {1:string[]} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 61 | Читання режиму ритму сну | читання/запит | SleepRhythmMonitorRepository.getSleepRhythmMonitorFromDevice |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 62 | Запис режиму ритму сну | запис/дія | SleepRhythmMonitorRepository.setSleepRhythmMonitor | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 63 | Читання нагадування ритму сну | читання/запит | SleepRhythmMonitorRepository.getSleepRhythmRemindFromDevice |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 64 | Запит тренування в залі | запис/дія | SportGymSender.sendSportRequestToWear | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 65 | Дані тренування в залі (темп, швидкість) | запис/дія | SportGymSender.sendPhoneSportDataToWear; SportGymSender.setGymPace; SportGymSender.setGymSpeed | пакет.поле 10 → обгортка qya case 52 → sya {1:int32?, 2:float, 3:int32?, 4:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 67 | Читання налаштувань і стану залу | читання/запит | DeviceModelExtKt.getGYMSettings; GymDeviceModel.getGymLock; GymDeviceModel.isGymUpdating | пакет.поле 10 → обгортка qya case 54 → cza$a {1:cza[] {1:int32/enum?, 2:int?}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 68 | Запис налаштувань залу | запис/дія | DeviceModelExtKt.setGYMSettings | пакет.поле 10 → обгортка qya case 54 → cza$a {1:cza[] {1:int32/enum?, 2:int?}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 69 | Запис нагадування ритму сну | запис/дія | SleepRhythmMonitorRepository.setSleepRhythmRemind | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 70 | Запис профілю користувача для досліджень | запис/дія | ResearchCommandPb.setResearchUserProfile | пакет.поле 10 → обгортка qya case 82 → r0b {1:int32?, 2:int32?, 3:float, 4:int32?, 5:int32/enum?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 71 | Список ID досліджень за сьогодні | читання/запит | MedicalWearPbImpl.getTodayFitnessIds | пакет.поле 10 → обгортка qya case 5 → r1b {1:int32?} | Варіант тих самих запитів для даних досліджень (research): ті самі Data ID й та сама доставка через MASS. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 72 | Список ID досліджень за історію | читання/запит | MedicalWearPbImpl.getHistoryFitnessIds |  | Варіант тих самих запитів для даних досліджень (research): ті самі Data ID й та сама доставка через MASS. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 74 | Запит медичних даних/досліджень | читання/запит | MedicalWearPbImpl.requestMedicalData |  | Варіант тих самих запитів для даних досліджень (research): ті самі Data ID й та сама доставка через MASS. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 75 | Підтвердження ID досліджень | змішано | MedicalWearPbImpl.confirmFitnessId | пакет.поле 10 → обгортка qya case 3 → bytes | Варіант тих самих запитів для даних досліджень (research): ті самі Data ID й та сама доставка через MASS. |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 76 | Оновлення дослідження застосунку | запис/дія | ResearchCommandPb.updateAppResearch | пакет.поле 10 → обгортка qya case 60 → g0b {1:int32?, 2:int32?, 3:bool, 4:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 77 | Синхронізація списку досліджень застосунку | запис/дія | ResearchCommandPb.syncAppResearchList | пакет.поле 10 → обгортка qya case 61 → g0b$a {1:g0b[] {1:int32?, 2:int32?, 3:bool, 4:int32?}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 78 | Синхронізація списку досліджень пристрою | запис/дія | ResearchCommandPb.syncDeviceResearchList |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 79 | Запит калібрування дослідження | читання/запит | ResearchCommandPb.requestResearchCalibration; ResearchCommandPb.requestResearchCalibration2 | пакет.поле 10 → обгортка qya case 63 → l0b {1:int32?, 2:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 82 | Налаштування дослідження тиску (BP) | запис/дія | ResearchCommandPb.setBPResearch | пакет.поле 10 → обгортка qya case 65 → k0b {1:int32?, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 4:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 83 | Керування Just Dance з телефона | запис/дія | JustDanceControlSender.sendPhoneControl | пакет.поле 10 → обгортка qya case 66 → pza {1:int32?, 2:int32?, 3:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 87 | Синхронізація плану тренувань | запис/дія | TrainPlanDeviceUtils.syncTraining2Device | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 88 | Зупинка плану тренувань | запис/дія | TrainPlanDeviceUtils.stopTrainingPlan |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 90 | Запит калібрування HBPM | читання/запит | ResearchCommandPb.requestHBPMCalibration | пакет.поле 10 → обгортка qya case 69 → h0b {1:int32?, 2:int32?, 3:int32?, 4:int32?, 5:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 91 | Читання стану калібрування HBPM | читання/запит | ResearchCommandPb.getHBPMCalibrationStatus |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 92 | Запит курсів | читання/запит | CourseTransmitImpl.queryCourses |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 93 | Передача ID курсу | змішано | CourseTransmitImpl.courseIdTransmit | пакет.поле 10 → обгортка qya case 72 → fza$a {1:int64[]} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 94 | Видалення курсу | запис/дія | CourseTransmitImpl.deleteCourse | пакет.поле 10 → обгортка qya case 72 → fza$a {1:int64[]} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 95 | Старт курсу | запис/дія | CourseTransmitImpl.startCourse | пакет.поле 10 → обгортка qya case 73 → fza$b {1:int64} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 97 | Синхронізація записів навантаження | запис/дія | PhysicalDataSender.syncTrainingLoadRecord | пакет.поле 10 → обгортка qya case 76 → w1b$a {1:w1b[] {1:int32/enum?, 2:xt4 {1:int?, 2:int?, 3:string, 4:string}, 3:int32?, 4:int32?, 5:int32?, 6:int32?, 7:a1b {1:int32?, 2:int64, 3:string}}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 98 | Синхронізація профілю навантаження | запис/дія | PhysicalDataSender.syncTrainingLoadProfile | пакет.поле 10 → обгортка qya case 77 → v1b {1:int32?, 2:xt4 {1:int?, 2:int?, 3:string, 4:string}, 3:int32?, 4:xt4 {1:int?, 2:int?, 3:string, 4:string}, 5:int32?[]} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 99 | Запис нагадування оцінки сну (дослідження) | запис/дія | ResearchCommandPb.setSleepResearchEvaluateReminder | пакет.поле 10 → обгортка qya case 78 → p0b {1:int32?, 2:vt4[] {1:int32?, 2:int32?, 3:int32?, 4:int32?}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 100 | Читання результату оцінки сну | читання/запит | ResearchCommandPb.getSleepReesearchEvaluateResult |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 101 | Читання моніторингу температури | читання/запит | CurseMainVM.getTempMonitor; TemperatureSettingViewModel.getDeviceTemperatureSetting |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 102 | Запис моніторингу температури | запис/дія | CurseMainVM.openTempMonitor; TemperatureSettingViewModel.setTemperatureSetting | пакет.поле 10 → обгортка qya case 80 → t1b {1:bool, 2:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 103 | Читання активності судин | читання/запит | ResearchCommandPb.getBloodVesselActivity |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 104 | Читання профілю користувача (дослідження) | читання/запит | ResearchCommandPb.getResearchUserProfile |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 105 | Запит завантажених районів офлайн-карт | читання/запит | OfflineMapManagerViewModel.queryDownloadDistricts; OfflineMapUtils.checkWearMapPrepareStatus | пакет.поле 10 → обгортка qya case 84 → oza$a {1:int32?, 2:string, 3:string} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 106 | Керування офлайн-картою | змішано | OfflineMapManagerViewModel.manageOfflineMap | пакет.поле 10 → обгортка qya case 84 → oza$a {1:int32?, 2:string, 3:string} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 107 | Підписка на статус офлайн-карти | змішано | OfflineMapManagerViewModel.registerOfflineMapStatus |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 109 | Відписка від статусу офлайн-карти | змішано | OfflineMapManagerViewModel.unregisterOfflineMapStatus |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 111 | Перемикання вторинного дисплея спорту | змішано | SportSecondaryDisplayState.onSwitchSecondaryDisplay | пакет.поле 10 → обгортка qya case 87 → m1b {1:bool, 2:int32/enum?, 3:int32?, 4:string} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 113 | Запис HRV сну на пристрій | запис/дія | SleepHrvWriteBackUtils.sendToDevice | пакет.поле 10 → обгортка qya case None |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 116 | Читання даних харчування | читання/запит | HeatViewModel.queryDeviceDietData |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 117 | Запис даних харчування | змішано | HeatViewModel$syncDeviceDietData$1.invokeSuspend | пакет.поле 10 → обгортка qya case 91 → eya$b {1:eya$a[] {1:nt4 {1:int32?, 2:int32?, 3:int32?}, 2:int32?, 3:eya[] {1:int32?, 2:int32?, 3:xt4, 4:int32?, 5:int32?}}} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 118 | Читання ключа підсумків | читання/запит | SummaryManager.getDeviceSummaryKey |  |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 119 | Синхронізація підсумків на пристрій | запис/дія | SummaryManager.syncSummaryToDevice | пакет.поле 10 → обгортка qya case 93 → hza$b {1:int32?, 2:int32?, 3:int32?, 4:hza[] {1:int32?, 2:int32?, 3:hza$a {3:hza$c[], 4:int32?}, 4:hza$a {3:hza$c[], 4:int32?}, 5:int32?}, 5:hza$d$a {1:hza$d[] {1:string}}, 6:int32?, 7:int32?} |  |
| 8 | Здоров'я, спорт, дослідження (Fitness) | 126 | Надсилання прогресу vitality | запис/дія | MiVitalityProgressSender.sendToWear | пакет.поле 10 → обгортка qya case 99 → e2b$b {1:e2b[] {1:int32?, 2:e2b$a[] {1:int32/enum?, 2:int32?, 3:int32?}}} |  |
| 9 | eSIM | 1 | Читання даних eUICC | читання/запит | BluetoothSender.getEuiccInfo | пакет.поле 11 → обгортка mpg case None |  |
| 9 | eSIM | 2 | Читання профілів eSIM | читання/запит | BluetoothSender.loadProfiles | пакет.поле 11 → обгортка mpg case None |  |
| 9 | eSIM | 3 | Операція над профілем | змішано | BluetoothSender.operateProfile | пакет.поле 11 → обгортка mpg case None |  |
| 9 | eSIM | 5 | Підготовка завантаження профілю | запис/дія | BluetoothSender.prepareDownloadProfile | пакет.поле 11 → обгортка mpg case None |  |
| 9 | eSIM | 6 | Завантаження профілю | змішано | BluetoothSender.downloadProfile | пакет.поле 11 → обгортка mpg case None |  |
| 9 | eSIM | 9 | Відповідь HTTP | змішано | BluetoothSender.responseHttp | пакет.поле 11 → обгортка mpg case None |  |
| 10 | Погода | 0 | Погода: поточна | змішано | BlueToothSender.handleWeather | пакет.поле 12 → обгортка a8u case 1 → e8u {1:d8u {1:string, 2:string, 3:string, 4:string, 5:bool}, 2:int32?, 3:pt4 {1:string, 2:int?}, 4:pt4 {1:string, 2:int?}, 5:pt4 {1:string, 2:int?}, 6:pt4 {1:string, 2:int?}, 7:pt4 {1:string, 2:int?}, 8:w7u$a {1:w7u[] {1:string, 2:string, 3:string, 4:string, 5:string}}, 9:float} |  |
| 10 | Погода | 1 | Погода: прогноз | змішано | BlueToothSender.handleWeather | пакет.поле 12 → обгортка a8u case 2 → c8u {1:d8u {1:string, 2:string, 3:string, 4:string, 5:bool}, 2:c8u$a$a {1:c8u$a[] {1:pt4, 2:ut4, 3:ut4, 4:string, 5:y7u, 6:pt4}}} |  |
| 10 | Погода | 2 | Погода: додаткові дані | змішано | BlueToothSender.handleWeather | пакет.поле 12 → обгортка a8u case 2 → c8u {1:d8u {1:string, 2:string, 3:string, 4:string, 5:bool}, 2:c8u$a$a {1:c8u$a[] {1:pt4, 2:ut4, 3:ut4, 4:string, 5:y7u, 6:pt4}}} |  |
| 10 | Погода | 4 | Погода: тиск | змішано | BlueToothSender.handleWeatherPressure | пакет.поле 12 → обгортка a8u case None |  |
| 10 | Погода | 5 | Оновлення локації й списку міст | запис/дія | SyncWeatherManagerImp.updateBLEDeviceLocation; WeatherSetViewModel$getBleCityList$1$1.invokeSuspend |  |  |
| 10 | Погода | 6 | Оновлення списку міст | запис/дія | SyncWeatherManagerImp$updateBLEDeviceLocation$2.onSuccess; WeatherSetViewModel.updateCityList | пакет.поле 12 → обгортка a8u case 4 → x7u$a {1:x7u[] {1:string, 2:string}} |  |
| 10 | Погода | 7 | Додавання міста | змішано | WeatherSetViewModel$addCityKeyForBleL67$1$1.invokeSuspend | пакет.поле 12 → обгортка a8u case 5 → x7u {1:string, 2:string} |  |
| 10 | Погода | 8 | Видалення міста | змішано | WeatherSetViewModel$removeCityKey$1$1.invokeSuspend | пакет.поле 12 → обгортка a8u case 4 → x7u$a {1:x7u[] {1:string, 2:string}} |  |
| 10 | Погода | 9 | Читання конфігурації погоди | змішано | WeatherSetViewModel$getL67BleWeatherConfig$1$1.invokeSuspend |  |  |
| 10 | Погода | 10 | Запис конфігурації погоди і попереджень | змішано | WeatherSetViewModel$setBleWeatherConfig$1$1.invokeSuspend; WeatherSetViewModel$setBleWeatherConfigAlert$1$1.invokeSuspend | пакет.поле 12 → обгортка a8u case 6 → b8u {1:int32/enum?, 2:int32/enum?} |  |
| 10 | Погода | 12 | Ультрафіолетовий індекс | запис/дія | BlueToothSender.sendUltravioletInfo | пакет.поле 12 → обгортка a8u case None |  |
| 11 | Акції | 0 | Додавання інформації про акцію | запис/дія | StockSearchViewModel.syncStockInfo | пакет.поле 13 → обгортка bzq case 1 → czq {1:string, 2:string, 3:string, 4:float, 5:float, 6:int32?, 7:int32?, 8:int32?} |  |
| 11 | Акції | 1 | Інформація про акції | змішано | BlueToothSender.handleStockInfo | пакет.поле 13 → обгортка bzq case 2 → czq$a {1:czq[] {1:string, 2:string, 3:string, 4:float, 5:float, 6:int32?, 7:int32?, 8:int32?}} |  |
| 11 | Акції | 2 | Видалення акції зі списку | запис/дія | StockListViewModel.delete | пакет.поле 13 → обгортка bzq case 3 → java/lang/String |  |
| 11 | Акції | 3 | Збереження списку акцій | запис/дія | StockListViewModel.saveList; StockSearchViewModel.syncStockList | пакет.поле 13 → обгортка bzq case 4 → dzq$a {1:dzq[] {1:string, 2:bool, 3:int32?}} |  |
| 11 | Акції | 4 | Читання списку символів акцій | читання/запит | BlueToothSender.getStockSymbolList |  |  |
| 12 | Календар | 1 | Календар: додавання або очищення подій | змішано | BlueToothSender.clearCalendar; BlueToothSender.handleCalendar | пакет.поле 14 → обгортка gq3 case 2 → hq3$a {1:hq3[] {1:string, 2:string, 3:string, 4:int32?, 5:int32?, 6:bool, 7:int32/enum?, 8:bool, 9:string}, 2:bool} |  |
| 13 | Фабричний режим, самоперевірка | 0 | Фабричний режим | змішано | FactoryTestFragment.doFactoryMode | пакет.поле 15 → обгортка d8a case None |  |
| 13 | Фабричний режим, самоперевірка | 1 | Налаштування NFC (фабричне) | змішано | FactoryTestViewModel.nfcConfig | пакет.поле 15 → обгортка d8a case 2 → f8a$a {1:f8a[] {1:string, 2:bytes}} |  |
| 13 | Фабричний режим, самоперевірка | 2 | Дамп журналів пристрою | змішано | DeviceModelExtKt.doFactoryDump; FactoryTestFragment.dumpDeviceLog |  |  |
| 13 | Фабричний режим, самоперевірка | 4 | Дамп медіа-журналу | змішано | FactoryTestFragment.dumpMediaLog |  |  |
| 13 | Фабричний режим, самоперевірка | 5 | Яскравість (фабрична) | змішано | FactoryTestFragment$setBrightness$1.onDialogClick | пакет.поле 15 → обгортка d8a case None |  |
| 13 | Фабричний режим, самоперевірка | 6 | Режим самоперевірки | читання/запит | SelfCheckDebugViewModel.getDeviceMode; SelfCheckResultViewModel.getDeviceMode |  |  |
| 13 | Фабричний режим, самоперевірка | 7 | Перемикання самоперевірки | запис/дія | SelfCheckCmdSenderKt.sendSelfCheckCmd; SelfCheckDebugViewModel.switchSelfCheckMode | пакет.поле 15 → обгортка d8a case 7 → l8a {1:int32/enum?} |  |
| 13 | Фабричний режим, самоперевірка | 9 | Список застосунків CTA | змішано | DeviceInstallAPPInfoDebugViewModel$getCTAAppList$1$1.invokeSuspend |  |  |
| 13 | Фабричний режим, самоперевірка | 12 | Підписка на поведінку застосунків | змішано | DeviceInstallAPPInfoDebugViewModel$subscribeAppBehavior$1$1.invokeSuspend |  |  |
| 13 | Фабричний режим, самоперевірка | 13 | Відписка від поведінки застосунків | змішано | DeviceInstallAPPInfoDebugViewModel$unSubscribeAppBehavior$1$1.invokeSuspend |  |  |
| 13 | Фабричний режим, самоперевірка | 19 | Результат перевірки батареї | запис/дія | SelfCheckBatteryViewModel.sendSceneCheckResult | пакет.поле 15 → обгортка d8a case 21 → j8a$a {1:int32?, 2:float} |  |
| 14 | AFlash | 0 | Команда AFlash | запис/дія | AFlashPacketSender.sendCommand | пакет.поле 16 → обгортка v11 case None |  |
| 14 | AFlash | 7 | Ініціалізація AFlash | змішано | AFlashComponent$initAFlash$1.onConnectSuccess |  |  |
| 15 | Wear OS і магазин | 3 | Встановлення Wear OS циферблата | запис/дія | FaceBleInfoViewModel.installWearOsFace | пакет.поле 17 → обгортка d2h case None |  |
| 15 | Wear OS і магазин | 5 | Надсилання з магазину на годинник | запис/дія | MarketUtils.send2Watch | пакет.поле 17 → обгортка d2h case 4 → e2h {1:bytes} |  |
| 16 | Геолокація | 2 | Надсилання локації | змішано | BlueToothSender.postLocation | пакет.поле 18 → обгортка cfc case 3 → dfc {1:int32?, 2:double, 3:double, 4:double} |  |
| 17 | Будильники, годинники, нагадування, плани | 0 | Читання будильників | читання/запит | DeviceModelExtKt.getAlarmsByProto |  |  |
| 17 | Будильники, годинники, нагадування, плани | 2 | Додавання або оновлення будильника | запис/дія | DeviceModelExtKt.addOrUpdateProtoAlarmData | пакет.поле 19 → обгортка pl4 case 3 → rl4 {1:int32?, 2:rl4$a {2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:int32/enum?, 4:int32?, 5:bool, 6:string, 7:int32/enum?, 8:kt4 {1:int32?, 2:int32?}, 9:int64}} |  |
| 17 | Будильники, годинники, нагадування, плани | 4 | Видалення будильників | запис/дія | DeviceModelExtKt.deleteProtoAlarms | пакет.поле 19 → обгортка pl4 case 5 → ql4 {1:int32?[]} |  |
| 17 | Будильники, годинники, нагадування, плани | 5 | Синхронізація будильників | запис/дія | DeviceModelExtKt.syncProtoAlarm | пакет.поле 19 → обгортка pl4 case 3 → rl4 {1:int32?, 2:rl4$a {2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:int32/enum?, 4:int32?, 5:bool, 6:string, 7:int32/enum?, 8:kt4 {1:int32?, 2:int32?}, 9:int64}} |  |
| 17 | Будильники, годинники, нагадування, плани | 6 | Синхронізація буднів/вихідних | запис/дія | AlarmWeekdayHelper.syncWeekdayInfo | пакет.поле 19 → обгортка pl4 case 7 → mt4 {1:int32?, 2:string[], 3:string[]} |  |
| 17 | Будильники, годинники, нагадування, плани | 8 | Читання моделі сну | читання/запит | SleepModelManager.loadSleepModelData |  |  |
| 17 | Будильники, годинники, нагадування, плани | 9 | Запис моделі сну / часу | запис/дія | SleepModelManager.updateSleepModelData; SyncUtil.setSleepModelTime | пакет.поле 19 → обгортка pl4 case 9 → vl4 {1:int32/enum?, 2:vl4$a {1:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:int?}, 3:int32/enum?} |  |
| 17 | Будильники, годинники, нагадування, плани | 10 | Читання світового часу | читання/запит | WorldClockViewModel.getWorldClocksDefault |  |  |
| 17 | Будильники, годинники, нагадування, плани | 11 | Синхронізація світового часу | запис/дія | WorldClockViewModel.syncWorldTime2Libai | пакет.поле 19 → обгортка pl4 case 11 → wl4 {1:string[]} |  |
| 17 | Будильники, годинники, нагадування, плани | 13 | Видалення світового часу | запис/дія | WorldClockViewModel.deleteWordCLockDataDefault | пакет.поле 19 → обгортка pl4 case 11 → wl4 {1:string[]} |  |
| 17 | Будильники, годинники, нагадування, плани | 14 | Читання нагадувань/справ | читання/запит | EventMinderModel.getEventMinders; MiuiTodoSyncDeviceManager.syncMiuiTodoListToDeviceIfNeed; TodoRemindViewModel.requestDeviceTodoReminderData |  |  |
| 17 | Будильники, годинники, нагадування, плани | 15 | Додавання нагадувань | запис/дія | EventMinderModel$addEventMinderListForBle$1.onSuccess; EventMinderModel$updateEventMinderForBle$1.onSuccess; EventMinderModel.addEventMinderListForBle | пакет.поле 19 → обгортка pl4 case 15 → ul4 {1:int32?, 2:ul4$a {1:nt4 {1:int32?, 2:int32?, 3:int32?}, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:int32/enum?, 4:int32?, 5:string, 6:bool, 7:int32?, 8:int32?, 9:int64, 10:ul4$d[] {1:int32?, 2:int32?, 3:string, 4:bool}}} |  |
| 17 | Будильники, годинники, нагадування, плани | 16 | Сигнал будильника: вмикання/відкладення/вимкнення | змішано | AlarmConsoleService.alertBle; AlarmConsoleService.dismissBle | пакет.поле 19 → обгортка pl4 case 16 → sl4$a {1:int32/enum?, 2:sl4 {1:int32?, 2:int32?, 3:string}} |  |
| 17 | Будильники, годинники, нагадування, плани | 17 | Оновлення нагадування | запис/дія | EventMinderModel.updateEventMinderForBle | пакет.поле 19 → обгортка pl4 case 15 → ul4 {1:int32?, 2:ul4$a {1:nt4 {1:int32?, 2:int32?, 3:int32?}, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 3:int32/enum?, 4:int32?, 5:string, 6:bool, 7:int32?, 8:int32?, 9:int64, 10:ul4$d[] {1:int32?, 2:int32?, 3:string, 4:bool}}} |  |
| 17 | Будильники, годинники, нагадування, плани | 18 | Видалення нагадувань | запис/дія | EventMinderModel.deleteEventMinderItemsForBle; TodoRemindViewModel$deleteTodoReminderList$1.invokeSuspend | пакет.поле 19 → обгортка pl4 case None |  |
| 17 | Будильники, годинники, нагадування, плани | 19 | Синхронізація списку нагадувань (MIUI) | запис/дія | MiuiTodoSyncDeviceManager.syncReminderListToDevice | пакет.поле 19 → обгортка pl4 case 10 → ul4$b {1:ul4[] {1:int32?, 2:ul4$a {1:nt4, 2:vt4, 3:int32/enum?, 4:int32?, 5:string, 6:bool, 7:int32?, 8:int32?, 9:int64, 10:ul4$d[]}}, 2:int32?} |  |
| 17 | Будильники, годинники, нагадування, плани | 20 | Позначити виконаним | змішано | TodoRemindViewModel$markTodoRemindToDevice$1.invokeSuspend | пакет.поле 19 → обгортка pl4 case None |  |
| 18 | Медіа, музика, диктофон | 0 | Стан відтворення медіа/дозволів | запис/дія | MediaSyncManager.syncNoMusicPlay; MediaSyncManager.syncNoPermission | пакет.поле 20 → обгортка gih case 1 → kih {1:int32/enum?, 2:int32?, 3:string, 4:string, 5:string, 6:int32?, 7:int32?, 8:string} |  |
| 18 | Медіа, музика, диктофон | 1 | Пристрій відтворення за замовчуванням | запис/дія | MediaSyncManager.syncDefaultDevice | пакет.поле 20 → обгортка gih case 1 → kih {1:int32/enum?, 2:int32?, 3:string, 4:string, 5:string, 6:int32?, 7:int32?, 8:string} |  |
| 18 | Медіа, музика, диктофон | 3 | Читання списку пісень/конфігурації | читання/запит | MusicPushViewModel.loadConfig; MusicSettingsViewModel$getSongList$1.invokeSuspend |  |  |
| 18 | Медіа, музика, диктофон | 4 | Створення плейлиста | змішано | MusicSettingsViewModel$addSongList$1.invokeSuspend | пакет.поле 20 → обгортка gih case 4 → qih$a {1:int32/enum?, 2:int32?, 3:string, 4:bytes} |  |
| 18 | Медіа, музика, диктофон | 5 | Видалення плейлиста | змішано | MusicSettingsViewModel$onSongListRemove$1.invokeSuspend; MusicSongListSettingsViewModel$onSongListRemove$1.invokeSuspend | пакет.поле 20 → обгортка gih case 4 → qih$a {1:int32/enum?, 2:int32?, 3:string, 4:bytes} |  |
| 18 | Медіа, музика, диктофон | 6 | Перейменування плейлиста | змішано | MusicSettingsViewModel$onSongListRename$1.invokeSuspend | пакет.поле 20 → обгортка gih case 4 → qih$a {1:int32/enum?, 2:int32?, 3:string, 4:bytes} |  |
| 18 | Медіа, музика, диктофон | 7 | Читання плейлиста за ID | читання/запит | MusicSettingsViewModel.querySongListByID; MusicSongListSettingsViewModel$querySongList$1.invokeSuspend | пакет.поле 20 → обгортка gih case 4 → qih$a {1:int32/enum?, 2:int32?, 3:string, 4:bytes} |  |
| 18 | Медіа, музика, диктофон | 8 | Додавання пісні в плейлист | змішано | MusicSettingsViewModel$addSongToSongList$1.invokeSuspend; MusicSongListSettingsViewModel$addSongToSongList$1.invokeSuspend | пакет.поле 20 → обгортка gih case 4 → qih$a {1:int32/enum?, 2:int32?, 3:string, 4:bytes} |  |
| 18 | Медіа, музика, диктофон | 9 | Видалення пісні з плейлиста | змішано | MusicSettingsViewModel$removeSongFromSongList$1.invokeSuspend; MusicSongListSettingsViewModel$removeSongFromList$1.invokeSuspend | пакет.поле 20 → обгортка gih case 4 → qih$a {1:int32/enum?, 2:int32?, 3:string, 4:bytes} |  |
| 18 | Медіа, музика, диктофон | 10 | Читання пісень сторінками | читання/запит | MusicSettingsViewModel.getSongsByPage; MusicSongListSettingsViewModel.getSong; MusicSongListSettingsViewModel.getSongsOutList | пакет.поле 20 → обгортка gih case 6 → oih$c {1:int32?} |  |
| 18 | Медіа, музика, диктофон | 11 | Підготовка передачі файлу музики | змішано | MusicPushImpl.preSendFile | пакет.поле 20 → обгортка gih case 8 → oih$a {1:oih {1:bytes, 2:string, 3:int32?, 4:int32?, 5:string, 6:string}} |  |
| 18 | Медіа, музика, диктофон | 13 | Видалення пісні | змішано | MusicSettingsViewModel$removeSong$1.invokeSuspend | пакет.поле 20 → обгортка gih case 11 → oih$e {1:bytes} |  |
| 18 | Медіа, музика, диктофон | 15 | Читання списку записів диктофона | читання/запит | AudioRecordViewModel.loadDeviceRecordList; SyncFileSave.getMediaFiles |  |  |
| 18 | Медіа, музика, диктофон | 18 | Запит файлів | читання/запит | AudioRecordViewModel.requestFiles | пакет.поле 20 → обгортка gih case 16 → hih$a$a {1:hih$a[] {1:string, 2:bool}} |  |
| 18 | Медіа, музика, диктофон | 19 | Підтвердження отримання файлу | змішано | AudioRecordViewModel.askDeviceReceiveFileSuccess; SyncFileSave.askDeviceReceiveFileSuccess | пакет.поле 20 → обгортка gih case 15 → hih$a {1:string, 2:bool} |  |
| 18 | Медіа, музика, диктофон | 21 | Стан запису диктофона | читання/запит | RecordViewModel.requestRecordStatus |  |  |
| 18 | Медіа, музика, диктофон | 25 | Надсилання обкладинки музики | запис/дія | MusicCoverSender$CoverSendTask.prepareSendCover | пакет.поле 20 → обгортка gih case 21 → st4 {1:string, 2:int32?} |  |
| 19 | Голосовий асистент (AVS) | 0 | Інструкції AVS | запис/дія | DeviceModelExtKt.sendAvsInstructions | пакет.поле 21 → обгортка q61 case 1 → t61$a {1:t61[] {1:int32/enum?, 2:y61 {1:b71, 2:string}, 3:a71 {1:b71, 2:string, 3:string, 4:string, 5:string, 6:string, 7:c71$a, 8:int32/enum?}, 4:z61 {1:b71, 2:u61$a, 3:bool}, 5:s61 {1:string, 2:int32/enum?, 3:string, 4:string}, 6:x61 {1:string}, 7:int32/enum?, 12:r61$a {1:r61[]}, 13:v61 {1:bool, 2:bool}}} |  |
| 19 | Голосовий асистент (AVS) | 1 | Запис конфігурації AVS | запис/дія | DeviceModelExtKt.syncAVSConfigToDevice | пакет.поле 21 → обгортка q61 case 2 → com/xiaomi/wear/protobuf/nano/AlexaProtos$AlexaConfig |  |
| 19 | Голосовий асистент (AVS) | 2 | Читання конфігурації AVS | читання/запит | DeviceModelExtKt.loadAVSConfigFromDevice |  |  |
| 20 | Застосунки на годиннику, дані сторонніх | 0 | Читання встановлених застосунків | читання/запит | DeviceModelExtKt.getInstalledWatchApp |  |  |
| 20 | Застосунки на годиннику, дані сторонніх | 1 | Підготовка встановлення застосунку | запис/дія | DeviceModelExtKt.prepareInstallApp | пакет.поле 22 → обгортка szr case 2 → gzr {1:string, 2:int32?, 3:int32?} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 3 | Видалення застосунку | змішано | DeviceModelExtKt.uninstallApp | пакет.поле 22 → обгортка szr case 5 → lzr {1:string, 2:bytes} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 4 | Запуск застосунку | змішано | DeviceModelExtKt.launchApp | пакет.поле 22 → обгортка szr case 6 → ozr {1:lzr {1:string, 2:bytes}, 2:string} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 7 | Стан застосунків на телефоні | запис/дія | DeviceModelExtKt.syncPhoneAppStatus | пакет.поле 22 → обгортка szr case 8 → kzr {1:lzr {1:string, 2:bytes}, 2:int32/enum?} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 8 | Повідомлення застосунку / дані глюкози | запис/дія | DeviceModelExtKt.sendPhoneMessage; ThirdPartyDataManager.sendGlucoseResponseToWearThirdParty | пакет.поле 22 → обгортка szr case 9 → pzr {1:lzr {1:string, 2:bytes}, 2:bytes} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 11 | Ліцензія WeChat | запис/дія | DeviceContactUtilsKt.sendWeicharLicense2Device | пакет.поле 22 → обгортка szr case None |  |
| 20 | Застосунки на годиннику, дані сторонніх | 13 | Список домівок (смарт-дім) | запис/дія | DeviceModelsKt.syncHomeList | пакет.поле 22 → обгортка szr case 13 → qzr$a {1:qzr[] {1:int64, 2:int64, 3:string}} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 15 | Сцени (смарт-дім) | запис/дія | DeviceModelsKt.syncScene | пакет.поле 22 → обгортка szr case 15 → qzr$c$b {1:int64, 2:qzr$c[] {1:int64, 2:string, 3:int32?, 4:int64}} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 17 | Результат виконання | змішано | DeviceModelsKt.executeResult | пакет.поле 22 → обгортка szr case 17 → qzr$c$d {1:bool} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 19 | Розклад занять | запис/дія | SyncCourseClassHelper.syncCourseScheduleToDevice | пакет.поле 22 → обгортка szr case 18 → nzr {1:int64, 2:int32?, 3:nzr$b[] {1:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}, 2:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}}, 4:nzr$a[] {1:string, 2:int32?, 3:int32?, 4:int32?, 5:string, 6:string}} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 20 | Надсилання рівня глюкози | запис/дія | ThirdPartyDataManager.sendCurrentBloodSugarToWear | пакет.поле 22 → обгортка szr case 19 → mzr {1:int64, 2:float, 3:int32?, 4:bool} |  |
| 20 | Застосунки на годиннику, дані сторонніх | 21 | Стан застосунків на годиннику | читання/запит | DeviceModelExtKt.getWearAppStatus | пакет.поле 22 → обгортка szr case 5 → lzr {1:string, 2:bytes} |  |
| 21 | Контакти, SOS | 0 | Читання екстрених контактів | читання/запит | EmergencyContactSyncHelperImpl.loadData; EmergencyContactViewModel.getEmergencyContact; FallDetectionViewModel.loadData |  |  |
| 21 | Контакти, SOS | 1 | Запис екстрених контактів / SOS | запис/дія | EmergencyContactListViewModel.syncSosContactInfo; EmergencyContactSyncHelperImpl.syncMIUISosToDevice; EmergencyContactViewModel.sendEmergencyContact | пакет.поле 23 → обгортка m45 case None |  |
| 21 | Контакти, SOS | 3 | Надсилання контакту | запис/дія | BlueToothSender.sendContactInfo | пакет.поле 23 → обгортка m45 case 3 → n45 {1:string, 2:string} |  |
| 21 | Контакти, SOS | 4 | Читання часто використовуваних контактів | читання/запит | TopContactViewModel.getContactListFromDevice |  |  |
| 21 | Контакти, SOS | 5 | Додавання контакту | запис/дія | TopContactViewModel.addContact | пакет.поле 23 → обгортка m45 case 4 → n45$a {1:n45[] {1:string, 2:string}, 2:int32?, 3:int32?, 4:int32?} |  |
| 21 | Контакти, SOS | 7 | Синхронізація контактів | запис/дія | TopContactViewModel.syncContact | пакет.поле 23 → обгортка m45 case 4 → n45$a {1:n45[] {1:string, 2:string}, 2:int32?, 3:int32?, 4:int32?} |  |
| 21 | Контакти, SOS | 9 | Відповідь на SOS | змішано | EmergencyContactHelper.responseSos | пакет.поле 23 → обгортка m45 case None |  |
| 22 | Mass (передача файлів) | 0 | Mass: підготовка передачі (запит/відповідь) | запис/дія | MassDataCenter.sendPrepareRequest; MassDataCenter.sendPrepareResponse; MassDataHandler.prepareMass | пакет.поле 24 → обгортка t3h case 1 → x3h {1:int32?, 2:bytes, 3:int32?, 4:int32?} |  |
| 22 | Mass (передача файлів) | 1 | Mass: керування (скасування) | змішано | DeviceModelExtKt.massControl; MassDataHandler.cancelMass; SilentUpgradeExtKt.massControl | пакет.поле 24 → обгортка t3h case 3 → v3h {1:int32/enum?, 2:int32?, 3:bytes} |  |
| 23 | Взаємодія з іншими пристроями, різне | 1 | Обмін даними взаємодії (interconnection) | змішано | DeviceSettingsComponent$interconnectionDataHandler$1.handlePacket | пакет.поле 25 → обгортка d4f case 1 → l4f {1:int32?} |  |
| 23 | Взаємодія з іншими пристроями, різне | 3 | Синхронізація спільного пристрою (Mi Link) | запис/дія | MilinkExtKt.syncShareDevice |  |  |
| 23 | Взаємодія з іншими пристроями, різне | 4 | Оновлення спільного пристрою | запис/дія | MilinkExtKt.updateShareDevice |  |  |
| 23 | Взаємодія з іншими пристроями, різне | 8 | Результат керування | змішано | MilinkExtKt.buildControlResult |  |  |
| 23 | Взаємодія з іншими пристроями, різне | 10 | Список пристроїв Mi Link для трансляції | запис/дія | ScreenCastHandler.sendMiLinkDeviceListToDevice | пакет.поле 25 → обгортка d4f case None |  |
| 23 | Взаємодія з іншими пристроями, різне | 11 | Завершення попереднього перегляду | змішано | DevicePreviewNotifyUtils.reqFinished | пакет.поле 25 → обгортка d4f case 9 → s4f {1:string, 2:int32?} |  |
| 23 | Взаємодія з іншими пристроями, різне | 12 | Стан попереднього перегляду/підключення трансляції | запис/дія | DevicePreviewNotifyUtils.notifyPreviewStatus; ScreenCastHandler.sendConnectStateToDevice | пакет.поле 25 → обгортка d4f case 10 → t4f {1:string, 2:int32?} |  |
| 23 | Взаємодія з іншими пристроями, різне | 22 | Стан телефона (AICR, засоби для сну) | запис/дія | MiAicrManagerImp.sendPhoneState; SleepAidPhoneBottomMoveImp.sendPhoneState |  |  |
| 23 | Взаємодія з іншими пристроями, різне | 49 | Ігровий режим: команда | змішано | GameModeDataSender.gameCmd; GameModeExternalImp.handleGameModePacket | пакет.поле 25 → обгортка d4f case 37 → u3f {1:int32?} |  |
| 23 | Взаємодія з іншими пристроями, різне | 50 | Ігровий режим: читання стану | читання/запит | GameModeDataSender.getGameState | пакет.поле 25 → обгортка d4f case None |  |
| 23 | Взаємодія з іншими пристроями, різне | 52 | Ігровий режим: дані | запис/дія | GameModeDataSender.sendGameData |  |  |
| 23 | Взаємодія з іншими пристроями, різне | 58 | Стан Google Wallet | запис/дія | XmsComponent$Companion.syncGoogleWalletStatus | пакет.поле 25 → обгортка d4f case None |  |
| 23 | Взаємодія з іншими пристроями, різне | 61 | Читання налаштувань брифінгу | змішано | BriefingSettingsViewModel$getConfig$1$1.invokeSuspend |  |  |
| 23 | Взаємодія з іншими пристроями, різне | 62 | Запис налаштувань брифінгу | змішано | BriefingPushTimeViewModel$setPushTimeConfig$1$1.invokeSuspend; BriefingSettingsViewModel$setConfig$1$1.invokeSuspend | пакет.поле 25 → обгортка d4f case 49 → r3f$a {1:r3f[] {1:int32?, 2:bool, 3:int32?, 4:int32?, 5:vt4 {1:int32?, 2:int32?, 3:int32?, 4:int32?}}} |  |
