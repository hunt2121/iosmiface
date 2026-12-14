# Типові значення превʼю (редактор, «Головна», Studio)

Тут усі джерела, дозволені на браслеті (`supported`). Колонка «Значення» — те, що зараз показує превʼю. **Кожне значення має погодити автор**: у колонці «Згода» ставте ✅ або пишіть своє значення.

Вже вказано автором: кроки 7133, пульс 75, час 09:55, дата — 30.05.2026 (як було, субота). Автор погодив (✅) 23 змінені значення: цифри кроків/калорій/стояння/тренувань, цілі кроків/калорій/стояння, пульс 75, зона 2, мін 58, макс 124, прогрес тренувань 83, км 4.941. Решта колонки «Згода» ще не розглянута. Відстань у км — дробова (4.941: у превʼю це 4941 м, ділиться на 1000).

Де міняти: iOS `FaceEditor/Editor/Model/SampleData.swift` (`defaults` і правила нижче), Windows `windows/BandFace/Editor/Model/SampleData.cs` (`Defaults`). Правки робляться на обох платформах.

| Джерело | Назва | Значення | Звідки | Згода |
|---|---|---|---|---|
| `timeHour` | Година | 9 | час 09:55 | |
| `timeHourLow` | Година — одиниці (нижня цифра) | 9 | час 09:55 | |
| `timeHourHigh` | Година — десятки (верхня цифра) | 0 | час 09:55 | |
| `timeMinute` | Хвилина | 55 | час 09:55 | |
| `timeMinuteLow` | Хвилина — одиниці (нижня цифра) | 5 | час 09:55 | |
| `timeMinuteHigh` | Хвилина — десятки (верхня цифра) | 5 | час 09:55 | |
| `timeSecond` | Секунда | 36 | час 09:55 | |
| `timeSecondLow` | Секунда — одиниці (нижня цифра) | 6 | час 09:55 | |
| `timeSecondHigh` | Секунда — десятки (верхня цифра) | 3 | час 09:55 | |
| `timeCentiSecond` | Соті частки секунди | 36 | час 09:55 | |
| `timeCentiSecondLow` | Соті частки секунди — одиниці (нижня цифра) | 6 | час 09:55 | |
| `timeCentiSecondHigh` | Соті частки секунди — десятки (верхня цифра) | 3 | час 09:55 | |
| `timeHour12H` | Година у 12-год форматі | 9 | час 09:55 | |
| `dateYear` | Рік | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateYearDigit1` | Рік — цифра 1 | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateYearDigit2` | Рік — цифра 2 | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateYearDigit3` | Рік — цифра 3 | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateYearDigit4` | Рік — цифра 4 | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonth` | Місяць | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthLow` | Місяць — одиниці (нижня цифра) | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthHigh` | Місяць — десятки (верхня цифра) | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateDay` | День місяця | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateDayLow` | День місяця — одиниці (нижня цифра) | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateDayHigh` | День місяця — десятки (верхня цифра) | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeek` | День тижня (число) | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateLunarYear` | Місячний рік (кит. календар) | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateLunarMonth` | Місячний місяць | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateLunarDay` | Місячний день | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeekStringShortCN` | День тижня, кит. коротко | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeekStringFullCN` | День тижня, кит. повністю | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeekStringFullPascalEN` | День тижня, англ., повністю, Monday | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeekStringFullUpperEN` | День тижня, англ., повністю, MONDAY | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeekStringFullLowerEN` | День тижня, англ., повністю, monday | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeekStringShortPascalEN` | День тижня, англ., коротко, Monday | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeekStringShortUpperEN` | День тижня, англ., коротко, MONDAY | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateWeekStringShortLowerEN` | День тижня, англ., коротко, monday | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthStringShortCN` | Місяць, кит. коротко | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthStringFullPascalEN` | Місяць, англ., повністю, January | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthStringFullUpperEN` | Місяць, англ., повністю, JANUARY | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthStringFullLowerEN` | Місяць, англ., повністю, january | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthStringShortPascalEN` | Місяць, англ., коротко, January | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthStringShortUpperEN` | Місяць, англ., коротко, JANUARY | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateMonthStringShortLowerEN` | Місяць, англ., коротко, january | за замовчуванням 30.05.2026 | фіксована дата | |
| `miscIsPM` | Ознака PM | 0 | точне | |
| `miscIs24H` | Ознака 24-год формату | 1 | точне | |
| `miscTimeSection` | Період доби | 42 | типове (нічого не підійшло) | |
| `miscdateYestarday` | Вчорашня дата | 42 | типове (нічого не підійшло) | |
| `miscdateTomorrow` | Завтрашня дата | 42 | типове (нічого не підійшло) | |
| `dualtimeHour` | Другий часовий пояс: година | 12 | час 09:55 | |
| `dualtimeMinute` | Другий пояс: хвилина | 55 | час 09:55 | |
| `dualtimeSecond` | Другий пояс: секунда | 36 | час 09:55 | |
| `dualtimeHour12H` | Другий пояс: година 12H | 12 | час 09:55 | |
| `dualtimeHour24H` | Другий пояс: година 24H | 12 | час 09:55 | |
| `dualtimeCity` | Другий пояс: місто | 0 | час 09:55 | |
| `healthStepCount` | Кроки | 7133 | група «кроки» | |
| `healthStepCountDigit1` | Кроки — цифра 1 | 3 | точне | |
| `healthStepCountDigit2` | Кроки — цифра 2 | 3 | точне | |
| `healthStepCountDigit3` | Кроки — цифра 3 | 1 | точне | |
| `healthStepCountDigit4` | Кроки — цифра 4 | 7 | точне | |
| `healthStepCountDigit5` | Кроки — цифра 5 | 0 | точне | |
| `healthStepProgress` | Прогрес кроків до цілі | 71 | група «кроки» | |
| `healthStepKiloMeter` | Дистанція, км | 4.941 км | точне | |
| `healthStepTarget` | Ціль кроків | 10000 | точне | |
| `healthHeartRate` | Пульс | 75 | група «пульс» | |
| `healthHeartRateZone` | Пульсова зона | 2 | точне | |
| `healthHeartRateMin` | Мін. пульс | 58 | точне | |
| `healthHeartRateMax` | Макс. пульс | 124 | точне | |
| `healthCalorie` | Калорії | 320 | група «калорії» | |
| `healthCalorieValue` | Калорії (аліас, той самий ID) | 320 | група «калорії» | |
| `healthCalorieProgress` | Прогрес калорій | 46 | група «калорії» | |
| `healthCalorieTarget` | Ціль калорій | 500 | точне | |
| `healthStandCount` | Години стояння | 7 | група | |
| `healthStandProgress` | Прогрес стояння | 7 | група | |
| `healthStandTarget` | Ціль стояння | 12 | точне | |
| `healthOxygenSpO2` | SpO2 (кисень у крові) | 98 | група | |
| `healthPressureIndex` | Індекс стресу | 32 | група | |
| `healthBloodPressureUnit` | Одиниця тиску | 32 | група | |
| `healthSleepDuration` | Тривалість сну | 7 | група | |
| `healthSleepTargetProgress` | Прогрес цілі сну | 7 | група | |
| `healthExerciseDuration` | Тривалість тренувань | 25 | точне | |
| `healthExerciseProgress` | Прогрес тренувань | 83 | точне | |
| `healthExerciseTarget` | Ціль тренувань | 30 | точне | |
| `healthMiscTodayVitalityValue` | Vitality (PAI) за сьогодні | 24 | точне | |
| `healthMiscSevenDaysVitalityValue` | Vitality (PAI) за 7 днів | 78 | точне | |
| `healthBloodSugarValue` | Рівень цукру в крові | 5 | точне | |
| `healthBloodSugarUpdateTsString` | Час оновлення цукру (рядок) | 42 | типове (нічого не підійшло) | |
| `weatherCurrentSunRise` | Схід сонця | 18 | група | |
| `weatherCurrentSunSet` | Захід сонця | 18 | група | |
| `weatherCurrentSunRiseHour` | Схід: година | 6 | точне | |
| `weatherCurrentSunRiseMinute` | Схід: хвилина | 12 | точне | |
| `weatherCurrentSunSetHour` | Захід: година | 20 | точне | |
| `weatherCurrentSunSetMinute` | Захід: хвилина | 8 | точне | |
| `weatherTemperatureUnit` | Одиниця температури | 18 | група | |
| `weatherCurrentTemperature` | Поточна температура | 18 | група | |
| `weatherCurrentTemperatureFahrenheit` | Поточна температура, °F | 64 | точне | |
| `weatherCurrentHumidity` | Вологість | 55 | точне | |
| `weatherCurrentWeather` | Погодні умови (код) | 18 | група | |
| `weatherCurrentWindDirection` | Напрям вітру | 18 | група | |
| `weatherCurrentWindAngle` | Кут вітру | 225 | точне | |
| `weatherCurrentWindLevel` | Сила вітру (бали) | 3 | точне | |
| `weatherCurrentAirQualityIndex` | Індекс якості повітря (AQI) | 45 | точне | |
| `weatherCurrentPressure` | Атмосферний тиск | 1013 | точне | |
| `weatherCurrentUVIndex` | УФ-індекс | 3 | точне | |
| `weatherTodayTemperatureMax` | Сьогодні макс. | 22 | точне | |
| `weatherTodayTemperatureMin` | Сьогодні мін. | 12 | точне | |
| `weatherTodayTemperatureMaxFahrenheit` | Сьогодні макс., °F | 72 | точне | |
| `weatherTodayTemperatureMinFahrenheit` | Сьогодні мін., °F | 54 | точне | |
| `systemStatusBattery` | Заряд батареї | 80 | група «батарея» | |
| `systemStatusCharge` | Стан зарядки | 0 | точне | |
| `systemStatusDisturb` | Режим «Не турбувати» | 0 | стан | |
| `systemStatusBluetooth` | Bluetooth | 1 | стан | |
| `systemStatusWifi` | Wi‑Fi | 0 | точне | |
| `systemStatusScreenLock` | Блокування екрана | 0 | точне | |
| `systemSensorFusionAltitude` | Висота (барометр) | 120 | точне | |
| `appAlarmHour` | Будильник: година | 7 | точне | |
| `appAlarmMinute` | Будильник: хвилина | 30 | точне | |
| `dateLunarMonthLow` | Місячний місяць (кит. календар), одиниці | за замовчуванням 30.05.2026 | фіксована дата | |
| `dateLunarMonthHigh` | Місячний місяць (кит. календар), десятки | за замовчуванням 30.05.2026 | фіксована дата | |
| `dualtimeHourLow` | Другий пояс: година, одиниці | 2 | час 09:55 | |
| `dualtimeHourHigh` | Другий пояс: година, десятки | 1 | час 09:55 | |
| `dualtimeMinuteLow` | Другий пояс: хвилина, одиниці | 5 | час 09:55 | |
| `dualtimeMinuteHigh` | Другий пояс: хвилина, десятки | 5 | час 09:55 | |
| `dualtimeSecondLow` | Другий пояс: секунда, одиниці | 6 | час 09:55 | |
| `dualtimeSecondHigh` | Другий пояс: секунда, десятки | 3 | час 09:55 | |
| `healthCalorieValueDigit1` | Калорії, цифра 1 | 0 | точне | |
| `healthCalorieValueDigit2` | Калорії, цифра 2 | 2 | точне | |
| `healthCalorieValueDigit3` | Калорії, цифра 3 | 3 | точне | |
| `healthCalorieValueDigit4` | Калорії, цифра 4 | 0 | точне | |
| `healthCalorieValueDigit5` | Калорії, цифра 5 | 0 | точне | |
| `healthStandCountDigit1` | Години стояння, цифра 1 | 7 | точне | |
| `healthStandCountDigit2` | Години стояння, цифра 2 | 0 | точне | |
| `healthExerciseDurationDigit1` | Тривалість тренувань, цифра 1 | 5 | точне | |
| `healthExerciseDurationDigit2` | Тривалість тренувань, цифра 2 | 2 | точне | |
| `healthExerciseDurationDigit3` | Тривалість тренувань, цифра 3 | 0 | точне | |
