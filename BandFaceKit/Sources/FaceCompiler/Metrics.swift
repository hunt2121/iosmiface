// SPDX-License-Identifier: MIT
// Метрики (джерела даних) Band 10: розділи, групи, описи. Згенеровано з metrics.json (205 записів).
// Усі записи, крім хибних (tableError), лишаються в таблиці джерел компілятора: імпортований циферблат відкривається
// й збирається назад без втрат. Розділи керують лише вибором нових метрик у редакторі.

import Foundation

public enum MetricCategory: String, Sendable { case supported, luaOnly, unknown, unsupported, tableError }

public struct Metric: Sendable {
    public let name: String
    public let id: UInt16
    public let category: MetricCategory
    public let group: String
    public let description: String
    public let note: String
    /// Браслет може не віддавати дані (тиск, цукор)
    public var unreliable: Bool { note.lowercased().contains("дані не гарантовані") }
    /// Хибні записи (tableError) у вибір не потрапляють
    public var selectable: Bool { category != .tableError }
    public var idHex: String { "0x" + hexUpper(UInt32(id), width: 4) }
}


/// Розділ списку вибору метрик
public struct MetricSection: Sendable {
    public let category: MetricCategory
    /// Метрики, що показуються (у порядку груп time, health, weather, system, app)
    public var items: [Metric] = []
    /// Скільки метрик у розділі всього (для підпису, коли елементи сховані)
    public let total: Int
}

public enum MetricsCatalog {
    private static func m(_ name: String, _ id: UInt16, _ c: MetricCategory, _ group: String, _ desc: String, _ note: String) -> FaceCompiler.Metric {
        FaceCompiler.Metric(name: name, id: id, category: c, group: group, description: desc, note: note)
    }

    /// Усі 205 записів довідника, зокрема хибні
    public static let all: [FaceCompiler.Metric] = [
        m("timeHour", 0x1108, .supported, "time", "Година", ""),
        m("timeHourLow", 0x1109, .supported, "time", "Година — одиниці (нижня цифра)", ""),
        m("timeHourHigh", 0x110A, .supported, "time", "Година — десятки (верхня цифра)", ""),
        m("timeMinute", 0x1110, .supported, "time", "Хвилина", ""),
        m("timeMinuteLow", 0x1111, .supported, "time", "Хвилина — одиниці (нижня цифра)", ""),
        m("timeMinuteHigh", 0x1112, .supported, "time", "Хвилина — десятки (верхня цифра)", ""),
        m("timeSecond", 0x1118, .supported, "time", "Секунда", ""),
        m("timeSecondLow", 0x1119, .supported, "time", "Секунда — одиниці (нижня цифра)", ""),
        m("timeSecondHigh", 0x111A, .supported, "time", "Секунда — десятки (верхня цифра)", ""),
        m("timeCentiSecond", 0x1120, .supported, "time", "Соті частки секунди", ""),
        m("timeCentiSecondLow", 0x1121, .supported, "time", "Соті частки секунди — одиниці (нижня цифра)", ""),
        m("timeCentiSecondHigh", 0x1122, .supported, "time", "Соті частки секунди — десятки (верхня цифра)", ""),
        m("timeHour12H", 0x1128, .supported, "time", "Година у 12-год форматі", "Версії 24H (0x1130) рендерер не підтримує"),
        m("dateYear", 0x1208, .supported, "time", "Рік", ""),
        m("dateYearDigit1", 0x1209, .supported, "time", "Рік — цифра 1", ""),
        m("dateYearDigit2", 0x120A, .supported, "time", "Рік — цифра 2", ""),
        m("dateYearDigit3", 0x120B, .supported, "time", "Рік — цифра 3", ""),
        m("dateYearDigit4", 0x120C, .supported, "time", "Рік — цифра 4", ""),
        m("dateMonth", 0x1210, .supported, "time", "Місяць", ""),
        m("dateMonthLow", 0x1211, .supported, "time", "Місяць — одиниці (нижня цифра)", ""),
        m("dateMonthHigh", 0x1212, .supported, "time", "Місяць — десятки (верхня цифра)", ""),
        m("dateDay", 0x1218, .supported, "time", "День місяця", ""),
        m("dateDayLow", 0x1219, .supported, "time", "День місяця — одиниці (нижня цифра)", ""),
        m("dateDayHigh", 0x121A, .supported, "time", "День місяця — десятки (верхня цифра)", ""),
        m("dateWeek", 0x1220, .supported, "time", "День тижня (число)", ""),
        m("dateLunarYear", 0x1228, .supported, "time", "Місячний рік (кит. календар)", ""),
        m("dateLunarMonth", 0x1230, .supported, "time", "Місячний місяць", ""),
        m("dateLunarDay", 0x1238, .supported, "time", "Місячний день", ""),
        m("dateWeekStringShortCN", 0x1258, .supported, "time", "День тижня, кит. коротко", ""),
        m("dateWeekStringFullCN", 0x1259, .supported, "time", "День тижня, кит. повністю", ""),
        m("dateWeekStringFullPascalEN", 0x125A, .supported, "time", "День тижня, англ., повністю, Monday", ""),
        m("dateWeekStringFullUpperEN", 0x125B, .supported, "time", "День тижня, англ., повністю, MONDAY", ""),
        m("dateWeekStringFullLowerEN", 0x125C, .supported, "time", "День тижня, англ., повністю, monday", ""),
        m("dateWeekStringShortPascalEN", 0x125D, .supported, "time", "День тижня, англ., коротко, Monday", ""),
        m("dateWeekStringShortUpperEN", 0x125E, .supported, "time", "День тижня, англ., коротко, MONDAY", ""),
        m("dateWeekStringShortLowerEN", 0x125F, .supported, "time", "День тижня, англ., коротко, monday", ""),
        m("dateMonthStringShortCN", 0x1260, .supported, "time", "Місяць, кит. коротко", ""),
        m("dateMonthStringFullPascalEN", 0x1261, .supported, "time", "Місяць, англ., повністю, January", ""),
        m("dateMonthStringFullUpperEN", 0x1262, .supported, "time", "Місяць, англ., повністю, JANUARY", ""),
        m("dateMonthStringFullLowerEN", 0x1263, .supported, "time", "Місяць, англ., повністю, january", ""),
        m("dateMonthStringShortPascalEN", 0x1264, .supported, "time", "Місяць, англ., коротко, January", ""),
        m("dateMonthStringShortUpperEN", 0x1265, .supported, "time", "Місяць, англ., коротко, JANUARY", ""),
        m("dateMonthStringShortLowerEN", 0x1266, .supported, "time", "Місяць, англ., коротко, january", ""),
        m("miscIsPM", 0x1310, .supported, "time", "Ознака PM", ""),
        m("miscIs24H", 0x1318, .supported, "time", "Ознака 24-год формату", ""),
        m("miscTimeSection", 0x1320, .supported, "time", "Період доби", ""),
        m("miscdateYestarday", 0x1328, .supported, "time", "Вчорашня дата", "ID за прошивкою: вчора 0x1328, завтра 0x1330 (у нашій таблиці було навпаки)"),
        m("miscdateTomorrow", 0x1330, .supported, "time", "Завтрашня дата", "ID за прошивкою: вчора 0x1328, завтра 0x1330 (у нашій таблиці було навпаки)"),
        m("dualtimeHour", 0x1408, .supported, "time", "Другий часовий пояс: година", ""),
        m("dualtimeMinute", 0x1410, .supported, "time", "Другий пояс: хвилина", ""),
        m("dualtimeSecond", 0x1418, .supported, "time", "Другий пояс: секунда", ""),
        m("dualtimeHour12H", 0x1428, .supported, "time", "Другий пояс: година 12H", ""),
        m("dualtimeHour24H", 0x1430, .supported, "time", "Другий пояс: година 24H", ""),
        m("dualtimeCity", 0x1440, .supported, "time", "Другий пояс: місто", ""),
        m("healthStepCount", 0x2108, .supported, "health", "Кроки", ""),
        m("healthStepCountDigit1", 0x2109, .supported, "health", "Кроки — цифра 1", ""),
        m("healthStepCountDigit2", 0x210A, .supported, "health", "Кроки — цифра 2", ""),
        m("healthStepCountDigit3", 0x210B, .supported, "health", "Кроки — цифра 3", ""),
        m("healthStepCountDigit4", 0x210C, .supported, "health", "Кроки — цифра 4", ""),
        m("healthStepCountDigit5", 0x210D, .supported, "health", "Кроки — цифра 5", ""),
        m("healthStepProgress", 0x2110, .supported, "health", "Прогрес кроків до цілі", ""),
        m("healthStepKiloMeter", 0x2118, .supported, "health", "Дистанція, км", ""),
        m("healthStepTarget", 0x2120, .supported, "health", "Ціль кроків", ""),
        m("healthHeartRate", 0x2208, .supported, "health", "Пульс", ""),
        m("healthHeartRateZone", 0x2210, .supported, "health", "Пульсова зона", ""),
        m("healthHeartRateMin", 0x2218, .supported, "health", "Мін. пульс", ""),
        m("healthHeartRateMax", 0x2220, .supported, "health", "Макс. пульс", ""),
        m("healthCalorie", 0x2308, .supported, "health", "Калорії", "Аліас healthCalorieValue (той самий ID)"),
        m("healthCalorieValue", 0x2308, .supported, "health", "Калорії (аліас, той самий ID)", ""),
        m("healthCalorieProgress", 0x2310, .supported, "health", "Прогрес калорій", ""),
        m("healthCalorieTarget", 0x2318, .supported, "health", "Ціль калорій", ""),
        m("healthStandCount", 0x2408, .supported, "health", "Години стояння", ""),
        m("healthStandProgress", 0x2410, .supported, "health", "Прогрес стояння", ""),
        m("healthStandTarget", 0x2418, .supported, "health", "Ціль стояння", ""),
        m("healthOxygenSpO2", 0x2508, .supported, "health", "SpO2 (кисень у крові)", ""),
        m("healthPressureIndex", 0x2608, .supported, "health", "Індекс стресу", ""),
        m("healthBloodDiastolicPressureMmhg", 0x2708, .supported, "health", "Діастолічний тиск, мм рт. ст.", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
        m("healthBloodSystolicPressureMmhg", 0x2710, .supported, "health", "Систолічний тиск, мм рт. ст.", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
        m("healthBloodDiastolicPressureKpa", 0x2718, .supported, "health", "Діастолічний тиск, кПа", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
        m("healthBloodSystolicPressureKpa", 0x2720, .supported, "health", "Систолічний тиск, кПа", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
        m("healthBloodPressureUnit", 0x2728, .supported, "health", "Одиниця тиску", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
        m("healthSleepDuration", 0x2808, .supported, "health", "Тривалість сну", ""),
        m("healthSleepTargetProgress", 0x2818, .supported, "health", "Прогрес цілі сну", ""),
        m("healthExerciseDuration", 0x2908, .supported, "health", "Тривалість тренувань", ""),
        m("healthExerciseProgress", 0x2910, .supported, "health", "Прогрес тренувань", ""),
        m("healthExerciseTarget", 0x2918, .supported, "health", "Ціль тренувань", ""),
        m("healthMiscTodayVitalityValue", 0x2B18, .supported, "health", "Vitality (PAI) за сьогодні", ""),
        m("healthMiscSevenDaysVitalityValue", 0x2B20, .supported, "health", "Vitality (PAI) за 7 днів", ""),
        m("healthBloodSugarValue", 0x2C08, .supported, "health", "Рівень цукру в крові", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
        m("healthBloodSugarUpdateTsString", 0x2C10, .supported, "health", "Час оновлення цукру (рядок)", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
        m("weatherCurrentSunRise", 0x31D8, .supported, "weather", "Схід сонця", ""),
        m("weatherCurrentSunSet", 0x31E0, .supported, "weather", "Захід сонця", ""),
        m("weatherCurrentSunRiseHour", 0x31B0, .supported, "weather", "Схід: година", ""),
        m("weatherCurrentSunRiseMinute", 0x31B8, .supported, "weather", "Схід: хвилина", ""),
        m("weatherCurrentSunSetHour", 0x31C0, .supported, "weather", "Захід: година", ""),
        m("weatherCurrentSunSetMinute", 0x31C8, .supported, "weather", "Захід: хвилина", ""),
        m("weatherTemperatureUnit", 0x3108, .supported, "weather", "Одиниця температури", ""),
        m("weatherCurrentTemperature", 0x3120, .supported, "weather", "Поточна температура", ""),
        m("weatherCurrentTemperatureFahrenheit", 0x31D0, .supported, "weather", "Поточна температура, °F", ""),
        m("weatherCurrentHumidity", 0x3128, .supported, "weather", "Вологість", ""),
        m("weatherCurrentWeather", 0x3130, .supported, "weather", "Погодні умови (код)", ""),
        m("weatherCurrentWindDirection", 0x31A8, .supported, "weather", "Напрям вітру", ""),
        m("weatherCurrentWindAngle", 0x3138, .supported, "weather", "Кут вітру", ""),
        m("weatherCurrentWindLevel", 0x3148, .supported, "weather", "Сила вітру (бали)", ""),
        m("weatherCurrentAirQualityIndex", 0x3150, .supported, "weather", "Індекс якості повітря (AQI)", ""),
        m("weatherCurrentPressure", 0x3168, .supported, "weather", "Атмосферний тиск", ""),
        m("weatherCurrentUVIndex", 0x3178, .supported, "weather", "УФ-індекс", ""),
        m("weatherTodayTemperatureMax", 0x3218, .supported, "weather", "Сьогодні макс.", ""),
        m("weatherTodayTemperatureMin", 0x3220, .supported, "weather", "Сьогодні мін.", ""),
        m("weatherTodayTemperatureMaxFahrenheit", 0x3268, .supported, "weather", "Сьогодні макс., °F", ""),
        m("weatherTodayTemperatureMinFahrenheit", 0x3270, .supported, "weather", "Сьогодні мін., °F", ""),
        m("systemStatusBattery", 0x4108, .supported, "system", "Заряд батареї", ""),
        m("systemStatusCharge", 0x4110, .supported, "system", "Стан зарядки", ""),
        m("systemStatusDisturb", 0x4118, .supported, "system", "Режим «Не турбувати»", ""),
        m("systemStatusBluetooth", 0x4120, .supported, "system", "Bluetooth", ""),
        m("systemStatusWifi", 0x4128, .supported, "system", "Wi‑Fi", ""),
        m("systemStatusScreenLock", 0x4130, .supported, "system", "Блокування екрана", ""),
        m("systemSensorFusionAltitude", 0x4208, .supported, "system", "Висота (барометр)", ""),
        m("appAlarmHour", 0x5108, .supported, "app", "Будильник: година", ""),
        m("appAlarmMinute", 0x5110, .supported, "app", "Будильник: хвилина", ""),
        m("dateLunarMonthLow", 0x1231, .supported, "time", "Місячний місяць (кит. календар), одиниці", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("dateLunarMonthHigh", 0x1232, .supported, "time", "Місячний місяць (кит. календар), десятки", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("dualtimeHourLow", 0x1409, .supported, "time", "Другий пояс: година, одиниці", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("dualtimeHourHigh", 0x140A, .supported, "time", "Другий пояс: година, десятки", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("dualtimeMinuteLow", 0x1411, .supported, "time", "Другий пояс: хвилина, одиниці", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("dualtimeMinuteHigh", 0x1412, .supported, "time", "Другий пояс: хвилина, десятки", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("dualtimeSecondLow", 0x1419, .supported, "time", "Другий пояс: секунда, одиниці", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("dualtimeSecondHigh", 0x141A, .supported, "time", "Другий пояс: секунда, десятки", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthCalorieValueDigit1", 0x2309, .supported, "health", "Калорії, цифра 1", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthCalorieValueDigit2", 0x230A, .supported, "health", "Калорії, цифра 2", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthCalorieValueDigit3", 0x230B, .supported, "health", "Калорії, цифра 3", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthCalorieValueDigit4", 0x230C, .supported, "health", "Калорії, цифра 4", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthCalorieValueDigit5", 0x230D, .supported, "health", "Калорії, цифра 5", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthStandCountDigit1", 0x2409, .supported, "health", "Години стояння, цифра 1", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthStandCountDigit2", 0x240A, .supported, "health", "Години стояння, цифра 2", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthExerciseDurationDigit1", 0x2909, .supported, "health", "Тривалість тренувань, цифра 1", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthExerciseDurationDigit2", 0x290A, .supported, "health", "Тривалість тренувань, цифра 2", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthExerciseDurationDigit3", 0x290B, .supported, "health", "Тривалість тренувань, цифра 3", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
        m("healthSleepDurationMinute", 0x2800, .luaOnly, "health", "Тривалість сну, хв", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("healthSleepScore", 0x2810, .luaOnly, "health", "Оцінка сну", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("healthSleepQuality", 0x2820, .luaOnly, "health", "Якість сну", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("healthEnergyConsumed", 0x2A08, .luaOnly, "health", "Витрачена енергія", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("healthMiscRecoveryTime", 0x2B08, .luaOnly, "health", "Час відновлення", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("healthMiscRunPowerIndex", 0x2B10, .luaOnly, "health", "Індекс бігової сили", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherCurrentTemperatureFeel", 0x3118, .luaOnly, "weather", "Відчувається як", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherCurrentWindSpeed", 0x3140, .luaOnly, "weather", "Швидкість вітру", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherCurrentAirQualityLevel", 0x3158, .luaOnly, "weather", "Рівень якості повітря", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherCurrentChanceOfRain", 0x3160, .luaOnly, "weather", "Ймовірність опадів", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherCurrentVisibility", 0x3170, .luaOnly, "weather", "Видимість", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherCurrentDressIndex", 0x3180, .luaOnly, "weather", "Індекс одягу", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherTomorrowTemperatureMax", 0x3318, .luaOnly, "weather", "Завтра макс.", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherTomorrowTemperatureMin", 0x3320, .luaOnly, "weather", "Завтра мін.", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherTomorrowTemperatureMaxFahrenheit", 0x3368, .luaOnly, "weather", "Завтра макс., °F", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("weatherTomorrowTemperatureMinFahrenheit", 0x3370, .luaOnly, "weather", "Завтра мін., °F", "Є в таблиці Lua; бінарний рендерер відхиляє"),
        m("dateLunarStringYear", 0x1240, .unknown, "time", "Місячний календар: рік (рядок)", "Рендерер приймає, що показує, невідомо"),
        m("dateLunarStringMonth", 0x1248, .unknown, "time", "Місячний календар: місяць (рядок)", "Рендерер приймає, що показує, невідомо"),
        m("dateLunarStringDay", 0x1250, .unknown, "time", "Місячний календар: день (рядок)", "Рендерер приймає, що показує, невідомо"),
        m("dualtimeIsPM", 0x1420, .unknown, "time", "Другий пояс: ознака PM", "Рендерер приймає, що показує, невідомо"),
        m("dualtimeStringCity", 0x1438, .unknown, "time", "Другий пояс: назва міста (рядок)", "Рендерер приймає, що показує, невідомо"),
        m("healthSleepTarget", 0x2828, .unknown, "health", "Ціль сну", "Рендерер приймає, що показує, невідомо"),
        m("systemStatusVolume", 0x4138, .unknown, "system", "Гучність", "Рендерер приймає, що показує, невідомо"),
        m("systemSensorCompass", 0x4250, .unknown, "system", "Компас (напрямок)", "Рендерер приймає, що показує, невідомо"),
        m("systemSensorAtmosphericPressure", 0x4258, .unknown, "system", "Атмосферний тиск (барометр)", "Рендерер приймає, що показує, невідомо"),
        m("appSportNoFlyTime", 0x5208, .unknown, "app", "Тренування: показник «NoFly» (значення за назвою не з'ясовано)", "Рендерер приймає, що показує, невідомо"),
        m("appSportNoFlyTimeUnit", 0x5210, .unknown, "app", "Одиниця для «NoFly»", "Рендерер приймає, що показує, невідомо"),
        m("appSportSitTime", 0x5218, .unknown, "app", "Час у спокої (сидіння)", "Рендерер приймає, що показує, невідомо"),
        m("appSportSitTimeUnit", 0x5220, .unknown, "app", "Одиниця часу у спокої", "Рендерер приймає, що показує, невідомо"),
        m("timeHour24H", 0x1130, .unsupported, "time", "Година у 24-год форматі", "Рендерер для бінарних циферблатів не підтримує"),
        m("dateSexagenaryCycle", 0x1268, .unsupported, "time", "Китайський 60-річний цикл (стовбури й гілки)", "Рендерер для бінарних циферблатів не підтримує"),
        m("miscIsAM", 0x1308, .unsupported, "time", "Ознака AM", "Рендерер для бінарних циферблатів не підтримує"),
        m("miscdateDayAfterTomorrow", 0x1338, .unsupported, "time", "Дата післязавтра", "Рендерер для бінарних циферблатів не підтримує"),
        m("miscdateDayBeforeYestarday", 0x1340, .unsupported, "time", "Дата позавчора", "Рендерер для бінарних циферблатів не підтримує"),
        m("miscdateTomorrowWeak", 0x1348, .unsupported, "time", "День тижня завтра", "Рендерер для бінарних циферблатів не підтримує"),
        m("miscdateYestardayWeak", 0x1350, .unsupported, "time", "День тижня вчора", "Рендерер для бінарних циферблатів не підтримує"),
        m("miscdateDayThreeDaysAgo", 0x1358, .unsupported, "time", "Дата 3 дні тому", "Рендерер для бінарних циферблатів не підтримує"),
        m("miscdateDayThreeDaysFromNow", 0x1360, .unsupported, "time", "Дата через 3 дні", "Рендерер для бінарних циферблатів не підтримує"),
        m("healthOxygenSpO2Max", 0x2510, .unsupported, "health", "SpO2, максимум за добу", "Рендерер для бінарних циферблатів не підтримує"),
        m("healthOxygenSpO2Min", 0x2518, .unsupported, "health", "SpO2, мінімум за добу", "Рендерер для бінарних циферблатів не підтримує"),
        m("healthPressureMax", 0x2610, .unsupported, "health", "Стрес, максимум за добу", "Рендерер для бінарних циферблатів не підтримує"),
        m("healthPressureMin", 0x2618, .unsupported, "health", "Стрес, мінімум за добу", "Рендерер для бінарних циферблатів не підтримує"),
        m("weatherCurrentDrivePlateRestriction", 0x3188, .unsupported, "weather", "Обмеження руху за номерами авто (Китай)", "Рендерер для бінарних циферблатів не підтримує"),
        m("weatherCurrentAlert", 0x3190, .unsupported, "weather", "Погодне оповіщення (текст)", "Рендерер для бінарних циферблатів не підтримує"),
        m("weatherCurrentAlertLevel", 0x3198, .unsupported, "weather", "Рівень погодного оповіщення", "Рендерер для бінарних циферблатів не підтримує"),
        m("weatherCurrentUpdateTime", 0x31A0, .unsupported, "weather", "Час останнього оновлення погоди", "Рендерер для бінарних циферблатів не підтримує"),
        m("dateMoon", 0x1270, .unsupported, "time", "Фаза місяця сьогодні", "Рендерер для бінарних циферблатів не підтримує"),
        m("dateMoonTomorrow", 0x1278, .unsupported, "time", "Фаза місяця завтра", "Рендерер для бінарних циферблатів не підтримує"),
        m("dateMoonAfterTomorrow", 0x1280, .unsupported, "time", "Фаза місяця післязавтра", "Рендерер для бінарних циферблатів не підтримує"),
        m("dateMoonThreeTomorrow", 0x1288, .unsupported, "time", "Фаза місяця через 3 дні", "Рендерер для бінарних циферблатів не підтримує"),
        m("dateMoonFourDaysAgo", 0x1290, .unsupported, "time", "Фаза місяця 4 дні тому", "Рендерер для бінарних циферблатів не підтримує"),
        m("dateMoonFiveDaysAgo", 0x1298, .unsupported, "time", "Фаза місяця 5 днів тому", "Рендерер для бінарних циферблатів не підтримує"),
        m("dateMoonSixDaysAgo", 0x12A0, .unsupported, "time", "Фаза місяця 6 днів тому", "Рендерер для бінарних циферблатів не підтримує"),
        m("appSportTrainingStatus", 0x5228, .unsupported, "app", "Статус тренувань", "Рендерер для бінарних циферблатів не підтримує"),
        m("appSportTrainingLoad", 0x5230, .unsupported, "app", "Тренувальне навантаження", "Рендерер для бінарних циферблатів не підтримує"),
        m("appSportRecoveryTime", 0x5238, .unsupported, "app", "Час відновлення після тренування", "Рендерер для бінарних циферблатів не підтримує"),
        m("appSportRunPowerIndex", 0x5240, .unsupported, "app", "Індекс бігової сили", "Рендерер для бінарних циферблатів не підтримує"),
        m("appSportOxygenUpdateMax", 0x5248, .unsupported, "app", "Кисневий показник тренувань (VO2max; за назвою, не перевірено)", "Рендерер для бінарних циферблатів не підтримує"),
        m("healthMenstrualCountdown", 0x2D08, .unsupported, "health", "Відлік до початку циклу (жіноче здоров'я)", "Рендерер для бінарних циферблатів не підтримує"),
        m("weatherTomorrowWeatherFrom", 0x3128, .tableError, "weather", "Хибний запис: ID збігається з «weatherCurrentHumidity»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
        m("weatherTomorrowWeatherTo", 0x3130, .tableError, "weather", "Хибний запис: ID збігається з «weatherCurrentWeather»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
        m("weatherTomorrowWindDirectionFrom", 0x3138, .tableError, "weather", "Хибний запис: ID збігається з «weatherCurrentWindAngle»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
        m("weatherTomorrowWindDirectionTo", 0x3140, .tableError, "weather", "Хибний запис: ID збігається з «weatherCurrentWindSpeed»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
        m("weatherTomorrowWindSpeedFrom", 0x3148, .tableError, "weather", "Хибний запис: ID збігається з «weatherCurrentWindLevel»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
        m("weatherTomorrowWindSpeedTo", 0x3150, .tableError, "weather", "Хибний запис: ID збігається з «weatherCurrentAirQualityIndex»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
        m("weatherTomorrowAirQualityIndex", 0x3158, .tableError, "weather", "Хибний запис: ID збігається з «weatherCurrentAirQualityLevel»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
        m("weatherTomorrowChanceOfRain", 0x3160, .tableError, "weather", "Хибний запис: ID збігається з «weatherCurrentChanceOfRain»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
    ]

    private static let byNameMap: [String: FaceCompiler.Metric] = Dictionary(all.map { ($0.name, $0) }, uniquingKeysWith: { a, _ in a })

    public static func byName(_ name: String?) -> FaceCompiler.Metric? { name.flatMap { byNameMap[$0] } }

    /// Метрика за ID (перша не хибна; для аліасів — основна)
    public static func byId(_ id: UInt16) -> FaceCompiler.Metric? {
        all.filter { $0.selectable && $0.id == id }.min { $0.name.utf8.lexicographicallyPrecedes($1.name.utf8) }
    }

    /// Підпис невідомого ID: «0x1241»; nil, якщо source — не число
    public static func unknownIdHex(_ source: String) -> String? {
        if source.isEmpty || byName(source) != nil { return nil }
        guard source.allSatisfy({ $0.isHexDigit && $0.isASCII }) else { return nil }
        return "0x" + String(repeating: "0", count: max(0, 4 - source.count)) + source.uppercased()
    }

    public static let groups = ["time", "health", "weather", "system", "app"]

    /// Українська назва групи (для пошуку)
    public static func groupTitleUk(_ g: String) -> String {
        switch g {
        case "time": return "час дата"
        case "health": return "здоров'я"
        case "weather": return "погода"
        case "system": return "система"
        case "app": return "застосунки додатки"
        default: return g
        }
    }


    /// Метрику можна вибрати для нового елемента (Lua — ні)
    public static func pickable(_ m: Metric) -> Bool { m.category == .supported || m.category == .unknown || m.category == .unsupported }

    /// Перед вибором потрібне попередження («Не перевірено на Band 10» / «Не підтримується»)
    public static func needsWarning(_ m: Metric) -> Bool { m.category == .unknown || m.category == .unsupported }

    /// Розділи списку вибору. Без пошуку: «підтримуються» відкрито; Lua — лише підпис (елементи не показуються);
    /// невідомі й непідтримувані — лише коли ввімкнені. З пошуком: усі розділи, де є збіги (щоб було видно, чому метрика недоступна).
    public static func sections(query: String, showUnknown: Bool, showUnsupported: Bool, group: String = "") -> [MetricSection] {
        let searching = !query.trimmingCharacters(in: .whitespaces).isEmpty
        let found = search(query).filter { group.isEmpty || $0.group == group }
        var res: [MetricSection] = []
        for c in [MetricCategory.supported, .luaOnly, .unknown, .unsupported] {
            let items = found.filter { $0.category == c }.enumerated()
                .sorted { (groups.firstIndex(of: $0.element.group) ?? 99, $0.offset) < (groups.firstIndex(of: $1.element.group) ?? 99, $1.offset) }
                .map { $0.element }
            var sec = MetricSection(category: c, total: inCategory(c).count)
            let show = searching || c == .supported || c == .luaOnly || (c == .unknown && showUnknown) || (c == .unsupported && showUnsupported)
            if show && (c != .luaOnly || searching) { sec.items = items }
            if searching && sec.items.isEmpty { continue }     // розділи без збігів ховаються
            res.append(sec)
        }
        return res
    }

    public static func inCategory(_ c: MetricCategory) -> [FaceCompiler.Metric] { all.filter { $0.category == c } }

    /// Пошук одразу по всіх розділах (без урахування регістра): опис, назва, ID (hex, з 0x і без), група.
    /// Порожній запит — усі вибірні метрики.
    public static func search(_ query: String) -> [FaceCompiler.Metric] {
        let q = query.trimmingCharacters(in: .whitespaces)
        let sel = all.filter { $0.selectable }
        if q.isEmpty { return sel }
        let lq = q.lowercased()
        let hex = lq.hasPrefix("0x") ? String(lq.dropFirst(2)) : lq
        let hexQuery = !hex.isEmpty && hex.allSatisfy { $0.isHexDigit && $0.isASCII } && (lq.hasPrefix("0x") || hex.count >= 3)
        return sel.filter { m in
            m.description.lowercased().contains(lq) || m.name.lowercased().contains(lq) || m.group.lowercased().contains(lq)
                || groupTitleUk(m.group).contains(lq)
                || (hexQuery && String(repeating: "0", count: max(0, 4 - String(m.id, radix: 16).count)).appending(String(m.id, radix: 16)).contains(hex))
        }
    }
}
