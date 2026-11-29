// SPDX-License-Identifier: MIT
// Метрики (джерела даних) Band 10: розділи, групи, описи. Згенеровано з metrics.json (205 записів).
// Усі записи, крім хибних (TableError), лишаються в таблиці джерел компілятора: імпортований циферблат відкривається
// й збирається назад без втрат. Розділи керують лише вибором нових метрик у редакторі.

using System;
using System.Collections.Generic;
using System.Linq;

namespace BandFace.Faces
{
    public enum MetricCategory { Supported, LuaOnly, Unknown, Unsupported, TableError }

    public sealed class Metric
    {
        public string Name, Group, Description, Note;
        public ushort Id;
        public MetricCategory Category;
        /// <summary>Браслет може не віддавати дані (тиск, цукор)</summary>
        public bool Unreliable => Note.IndexOf("дані не гарантовані", StringComparison.OrdinalIgnoreCase) >= 0;
        /// <summary>Хибні записи (TableError) у вибір не потрапляють</summary>
        public bool Selectable => Category != MetricCategory.TableError;
        public string IdHex => "0x" + Id.ToString("X4");
    }


    /// <summary>Розділ списку вибору метрик</summary>
    public sealed class MetricSection
    {
        public MetricCategory Category;
        /// <summary>Метрики, що показуються (у порядку груп time, health, weather, system, app)</summary>
        public List<Metric> Items = new List<Metric>();
        /// <summary>Скільки метрик у розділі всього (для підпису, коли елементи сховані)</summary>
        public int Total;
    }

    public static class MetricsCatalog
    {
        static Metric M(string name, int id, MetricCategory c, string group, string desc, string note) =>
            new Metric { Name = name, Id = (ushort)id, Category = c, Group = group, Description = desc, Note = note };

        /// <summary>Усі 205 записів довідника, зокрема хибні</summary>
        public static readonly Metric[] All =
        {
            M("timeHour", 0x1108, MetricCategory.Supported, "time", "Година", ""),
            M("timeHourLow", 0x1109, MetricCategory.Supported, "time", "Година — одиниці (нижня цифра)", ""),
            M("timeHourHigh", 0x110A, MetricCategory.Supported, "time", "Година — десятки (верхня цифра)", ""),
            M("timeMinute", 0x1110, MetricCategory.Supported, "time", "Хвилина", ""),
            M("timeMinuteLow", 0x1111, MetricCategory.Supported, "time", "Хвилина — одиниці (нижня цифра)", ""),
            M("timeMinuteHigh", 0x1112, MetricCategory.Supported, "time", "Хвилина — десятки (верхня цифра)", ""),
            M("timeSecond", 0x1118, MetricCategory.Supported, "time", "Секунда", ""),
            M("timeSecondLow", 0x1119, MetricCategory.Supported, "time", "Секунда — одиниці (нижня цифра)", ""),
            M("timeSecondHigh", 0x111A, MetricCategory.Supported, "time", "Секунда — десятки (верхня цифра)", ""),
            M("timeCentiSecond", 0x1120, MetricCategory.Supported, "time", "Соті частки секунди", ""),
            M("timeCentiSecondLow", 0x1121, MetricCategory.Supported, "time", "Соті частки секунди — одиниці (нижня цифра)", ""),
            M("timeCentiSecondHigh", 0x1122, MetricCategory.Supported, "time", "Соті частки секунди — десятки (верхня цифра)", ""),
            M("timeHour12H", 0x1128, MetricCategory.Supported, "time", "Година у 12-год форматі", "Версії 24H (0x1130) рендерер не підтримує"),
            M("dateYear", 0x1208, MetricCategory.Supported, "time", "Рік", ""),
            M("dateYearDigit1", 0x1209, MetricCategory.Supported, "time", "Рік — цифра 1", ""),
            M("dateYearDigit2", 0x120A, MetricCategory.Supported, "time", "Рік — цифра 2", ""),
            M("dateYearDigit3", 0x120B, MetricCategory.Supported, "time", "Рік — цифра 3", ""),
            M("dateYearDigit4", 0x120C, MetricCategory.Supported, "time", "Рік — цифра 4", ""),
            M("dateMonth", 0x1210, MetricCategory.Supported, "time", "Місяць", ""),
            M("dateMonthLow", 0x1211, MetricCategory.Supported, "time", "Місяць — одиниці (нижня цифра)", ""),
            M("dateMonthHigh", 0x1212, MetricCategory.Supported, "time", "Місяць — десятки (верхня цифра)", ""),
            M("dateDay", 0x1218, MetricCategory.Supported, "time", "День місяця", ""),
            M("dateDayLow", 0x1219, MetricCategory.Supported, "time", "День місяця — одиниці (нижня цифра)", ""),
            M("dateDayHigh", 0x121A, MetricCategory.Supported, "time", "День місяця — десятки (верхня цифра)", ""),
            M("dateWeek", 0x1220, MetricCategory.Supported, "time", "День тижня (число)", ""),
            M("dateLunarYear", 0x1228, MetricCategory.Supported, "time", "Місячний рік (кит. календар)", ""),
            M("dateLunarMonth", 0x1230, MetricCategory.Supported, "time", "Місячний місяць", ""),
            M("dateLunarDay", 0x1238, MetricCategory.Supported, "time", "Місячний день", ""),
            M("dateWeekStringShortCN", 0x1258, MetricCategory.Supported, "time", "День тижня, кит. коротко", ""),
            M("dateWeekStringFullCN", 0x1259, MetricCategory.Supported, "time", "День тижня, кит. повністю", ""),
            M("dateWeekStringFullPascalEN", 0x125A, MetricCategory.Supported, "time", "День тижня, англ., повністю, Monday", ""),
            M("dateWeekStringFullUpperEN", 0x125B, MetricCategory.Supported, "time", "День тижня, англ., повністю, MONDAY", ""),
            M("dateWeekStringFullLowerEN", 0x125C, MetricCategory.Supported, "time", "День тижня, англ., повністю, monday", ""),
            M("dateWeekStringShortPascalEN", 0x125D, MetricCategory.Supported, "time", "День тижня, англ., коротко, Monday", ""),
            M("dateWeekStringShortUpperEN", 0x125E, MetricCategory.Supported, "time", "День тижня, англ., коротко, MONDAY", ""),
            M("dateWeekStringShortLowerEN", 0x125F, MetricCategory.Supported, "time", "День тижня, англ., коротко, monday", ""),
            M("dateMonthStringShortCN", 0x1260, MetricCategory.Supported, "time", "Місяць, кит. коротко", ""),
            M("dateMonthStringFullPascalEN", 0x1261, MetricCategory.Supported, "time", "Місяць, англ., повністю, January", ""),
            M("dateMonthStringFullUpperEN", 0x1262, MetricCategory.Supported, "time", "Місяць, англ., повністю, JANUARY", ""),
            M("dateMonthStringFullLowerEN", 0x1263, MetricCategory.Supported, "time", "Місяць, англ., повністю, january", ""),
            M("dateMonthStringShortPascalEN", 0x1264, MetricCategory.Supported, "time", "Місяць, англ., коротко, January", ""),
            M("dateMonthStringShortUpperEN", 0x1265, MetricCategory.Supported, "time", "Місяць, англ., коротко, JANUARY", ""),
            M("dateMonthStringShortLowerEN", 0x1266, MetricCategory.Supported, "time", "Місяць, англ., коротко, january", ""),
            M("miscIsPM", 0x1310, MetricCategory.Supported, "time", "Ознака PM", ""),
            M("miscIs24H", 0x1318, MetricCategory.Supported, "time", "Ознака 24-год формату", ""),
            M("miscTimeSection", 0x1320, MetricCategory.Supported, "time", "Період доби", ""),
            M("miscdateYestarday", 0x1328, MetricCategory.Supported, "time", "Вчорашня дата", "ID за прошивкою: вчора 0x1328, завтра 0x1330 (у нашій таблиці було навпаки)"),
            M("miscdateTomorrow", 0x1330, MetricCategory.Supported, "time", "Завтрашня дата", "ID за прошивкою: вчора 0x1328, завтра 0x1330 (у нашій таблиці було навпаки)"),
            M("dualtimeHour", 0x1408, MetricCategory.Supported, "time", "Другий часовий пояс: година", ""),
            M("dualtimeMinute", 0x1410, MetricCategory.Supported, "time", "Другий пояс: хвилина", ""),
            M("dualtimeSecond", 0x1418, MetricCategory.Supported, "time", "Другий пояс: секунда", ""),
            M("dualtimeHour12H", 0x1428, MetricCategory.Supported, "time", "Другий пояс: година 12H", ""),
            M("dualtimeHour24H", 0x1430, MetricCategory.Supported, "time", "Другий пояс: година 24H", ""),
            M("dualtimeCity", 0x1440, MetricCategory.Supported, "time", "Другий пояс: місто", ""),
            M("healthStepCount", 0x2108, MetricCategory.Supported, "health", "Кроки", ""),
            M("healthStepCountDigit1", 0x2109, MetricCategory.Supported, "health", "Кроки — цифра 1", ""),
            M("healthStepCountDigit2", 0x210A, MetricCategory.Supported, "health", "Кроки — цифра 2", ""),
            M("healthStepCountDigit3", 0x210B, MetricCategory.Supported, "health", "Кроки — цифра 3", ""),
            M("healthStepCountDigit4", 0x210C, MetricCategory.Supported, "health", "Кроки — цифра 4", ""),
            M("healthStepCountDigit5", 0x210D, MetricCategory.Supported, "health", "Кроки — цифра 5", ""),
            M("healthStepProgress", 0x2110, MetricCategory.Supported, "health", "Прогрес кроків до цілі", ""),
            M("healthStepKiloMeter", 0x2118, MetricCategory.Supported, "health", "Дистанція, км", ""),
            M("healthStepTarget", 0x2120, MetricCategory.Supported, "health", "Ціль кроків", ""),
            M("healthHeartRate", 0x2208, MetricCategory.Supported, "health", "Пульс", ""),
            M("healthHeartRateZone", 0x2210, MetricCategory.Supported, "health", "Пульсова зона", ""),
            M("healthHeartRateMin", 0x2218, MetricCategory.Supported, "health", "Мін. пульс", ""),
            M("healthHeartRateMax", 0x2220, MetricCategory.Supported, "health", "Макс. пульс", ""),
            M("healthCalorie", 0x2308, MetricCategory.Supported, "health", "Калорії", "Аліас healthCalorieValue (той самий ID)"),
            M("healthCalorieValue", 0x2308, MetricCategory.Supported, "health", "Калорії (аліас, той самий ID)", ""),
            M("healthCalorieProgress", 0x2310, MetricCategory.Supported, "health", "Прогрес калорій", ""),
            M("healthCalorieTarget", 0x2318, MetricCategory.Supported, "health", "Ціль калорій", ""),
            M("healthStandCount", 0x2408, MetricCategory.Supported, "health", "Години стояння", ""),
            M("healthStandProgress", 0x2410, MetricCategory.Supported, "health", "Прогрес стояння", ""),
            M("healthStandTarget", 0x2418, MetricCategory.Supported, "health", "Ціль стояння", ""),
            M("healthOxygenSpO2", 0x2508, MetricCategory.Supported, "health", "SpO2 (кисень у крові)", ""),
            M("healthPressureIndex", 0x2608, MetricCategory.Supported, "health", "Індекс стресу", ""),
            M("healthBloodDiastolicPressureMmhg", 0x2708, MetricCategory.Supported, "health", "Діастолічний тиск, мм рт. ст.", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
            M("healthBloodSystolicPressureMmhg", 0x2710, MetricCategory.Supported, "health", "Систолічний тиск, мм рт. ст.", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
            M("healthBloodDiastolicPressureKpa", 0x2718, MetricCategory.Supported, "health", "Діастолічний тиск, кПа", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
            M("healthBloodSystolicPressureKpa", 0x2720, MetricCategory.Supported, "health", "Систолічний тиск, кПа", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
            M("healthBloodPressureUnit", 0x2728, MetricCategory.Supported, "health", "Одиниця тиску", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
            M("healthSleepDuration", 0x2808, MetricCategory.Supported, "health", "Тривалість сну", ""),
            M("healthSleepTargetProgress", 0x2818, MetricCategory.Supported, "health", "Прогрес цілі сну", ""),
            M("healthExerciseDuration", 0x2908, MetricCategory.Supported, "health", "Тривалість тренувань", ""),
            M("healthExerciseProgress", 0x2910, MetricCategory.Supported, "health", "Прогрес тренувань", ""),
            M("healthExerciseTarget", 0x2918, MetricCategory.Supported, "health", "Ціль тренувань", ""),
            M("healthMiscTodayVitalityValue", 0x2B18, MetricCategory.Supported, "health", "Vitality (PAI) за сьогодні", ""),
            M("healthMiscSevenDaysVitalityValue", 0x2B20, MetricCategory.Supported, "health", "Vitality (PAI) за 7 днів", ""),
            M("healthBloodSugarValue", 0x2C08, MetricCategory.Supported, "health", "Рівень цукру в крові", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
            M("healthBloodSugarUpdateTsString", 0x2C10, MetricCategory.Supported, "health", "Час оновлення цукру (рядок)", "Є в рендерері, але датчика в Band 10, схоже, немає: дані не гарантовані"),
            M("weatherCurrentSunRise", 0x31D8, MetricCategory.Supported, "weather", "Схід сонця", ""),
            M("weatherCurrentSunSet", 0x31E0, MetricCategory.Supported, "weather", "Захід сонця", ""),
            M("weatherCurrentSunRiseHour", 0x31B0, MetricCategory.Supported, "weather", "Схід: година", ""),
            M("weatherCurrentSunRiseMinute", 0x31B8, MetricCategory.Supported, "weather", "Схід: хвилина", ""),
            M("weatherCurrentSunSetHour", 0x31C0, MetricCategory.Supported, "weather", "Захід: година", ""),
            M("weatherCurrentSunSetMinute", 0x31C8, MetricCategory.Supported, "weather", "Захід: хвилина", ""),
            M("weatherTemperatureUnit", 0x3108, MetricCategory.Supported, "weather", "Одиниця температури", ""),
            M("weatherCurrentTemperature", 0x3120, MetricCategory.Supported, "weather", "Поточна температура", ""),
            M("weatherCurrentTemperatureFahrenheit", 0x31D0, MetricCategory.Supported, "weather", "Поточна температура, °F", ""),
            M("weatherCurrentHumidity", 0x3128, MetricCategory.Supported, "weather", "Вологість", ""),
            M("weatherCurrentWeather", 0x3130, MetricCategory.Supported, "weather", "Погодні умови (код)", ""),
            M("weatherCurrentWindDirection", 0x31A8, MetricCategory.Supported, "weather", "Напрям вітру", ""),
            M("weatherCurrentWindAngle", 0x3138, MetricCategory.Supported, "weather", "Кут вітру", ""),
            M("weatherCurrentWindLevel", 0x3148, MetricCategory.Supported, "weather", "Сила вітру (бали)", ""),
            M("weatherCurrentAirQualityIndex", 0x3150, MetricCategory.Supported, "weather", "Індекс якості повітря (AQI)", ""),
            M("weatherCurrentPressure", 0x3168, MetricCategory.Supported, "weather", "Атмосферний тиск", ""),
            M("weatherCurrentUVIndex", 0x3178, MetricCategory.Supported, "weather", "УФ-індекс", ""),
            M("weatherTodayTemperatureMax", 0x3218, MetricCategory.Supported, "weather", "Сьогодні макс.", ""),
            M("weatherTodayTemperatureMin", 0x3220, MetricCategory.Supported, "weather", "Сьогодні мін.", ""),
            M("weatherTodayTemperatureMaxFahrenheit", 0x3268, MetricCategory.Supported, "weather", "Сьогодні макс., °F", ""),
            M("weatherTodayTemperatureMinFahrenheit", 0x3270, MetricCategory.Supported, "weather", "Сьогодні мін., °F", ""),
            M("systemStatusBattery", 0x4108, MetricCategory.Supported, "system", "Заряд батареї", ""),
            M("systemStatusCharge", 0x4110, MetricCategory.Supported, "system", "Стан зарядки", ""),
            M("systemStatusDisturb", 0x4118, MetricCategory.Supported, "system", "Режим «Не турбувати»", ""),
            M("systemStatusBluetooth", 0x4120, MetricCategory.Supported, "system", "Bluetooth", ""),
            M("systemStatusWifi", 0x4128, MetricCategory.Supported, "system", "Wi‑Fi", ""),
            M("systemStatusScreenLock", 0x4130, MetricCategory.Supported, "system", "Блокування екрана", ""),
            M("systemSensorFusionAltitude", 0x4208, MetricCategory.Supported, "system", "Висота (барометр)", ""),
            M("appAlarmHour", 0x5108, MetricCategory.Supported, "app", "Будильник: година", ""),
            M("appAlarmMinute", 0x5110, MetricCategory.Supported, "app", "Будильник: хвилина", ""),
            M("dateLunarMonthLow", 0x1231, MetricCategory.Supported, "time", "Місячний місяць (кит. календар), одиниці", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("dateLunarMonthHigh", 0x1232, MetricCategory.Supported, "time", "Місячний місяць (кит. календар), десятки", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("dualtimeHourLow", 0x1409, MetricCategory.Supported, "time", "Другий пояс: година, одиниці", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("dualtimeHourHigh", 0x140A, MetricCategory.Supported, "time", "Другий пояс: година, десятки", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("dualtimeMinuteLow", 0x1411, MetricCategory.Supported, "time", "Другий пояс: хвилина, одиниці", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("dualtimeMinuteHigh", 0x1412, MetricCategory.Supported, "time", "Другий пояс: хвилина, десятки", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("dualtimeSecondLow", 0x1419, MetricCategory.Supported, "time", "Другий пояс: секунда, одиниці", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("dualtimeSecondHigh", 0x141A, MetricCategory.Supported, "time", "Другий пояс: секунда, десятки", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthCalorieValueDigit1", 0x2309, MetricCategory.Supported, "health", "Калорії, цифра 1", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthCalorieValueDigit2", 0x230A, MetricCategory.Supported, "health", "Калорії, цифра 2", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthCalorieValueDigit3", 0x230B, MetricCategory.Supported, "health", "Калорії, цифра 3", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthCalorieValueDigit4", 0x230C, MetricCategory.Supported, "health", "Калорії, цифра 4", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthCalorieValueDigit5", 0x230D, MetricCategory.Supported, "health", "Калорії, цифра 5", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthStandCountDigit1", 0x2409, MetricCategory.Supported, "health", "Години стояння, цифра 1", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthStandCountDigit2", 0x240A, MetricCategory.Supported, "health", "Години стояння, цифра 2", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthExerciseDurationDigit1", 0x2909, MetricCategory.Supported, "health", "Тривалість тренувань, цифра 1", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthExerciseDurationDigit2", 0x290A, MetricCategory.Supported, "health", "Тривалість тренувань, цифра 2", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthExerciseDurationDigit3", 0x290B, MetricCategory.Supported, "health", "Тривалість тренувань, цифра 3", "Через варіант ID (молодші 3 біти); віджет не перевірено"),
            M("healthSleepDurationMinute", 0x2800, MetricCategory.LuaOnly, "health", "Тривалість сну, хв", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("healthSleepScore", 0x2810, MetricCategory.LuaOnly, "health", "Оцінка сну", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("healthSleepQuality", 0x2820, MetricCategory.LuaOnly, "health", "Якість сну", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("healthEnergyConsumed", 0x2A08, MetricCategory.LuaOnly, "health", "Витрачена енергія", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("healthMiscRecoveryTime", 0x2B08, MetricCategory.LuaOnly, "health", "Час відновлення", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("healthMiscRunPowerIndex", 0x2B10, MetricCategory.LuaOnly, "health", "Індекс бігової сили", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherCurrentTemperatureFeel", 0x3118, MetricCategory.LuaOnly, "weather", "Відчувається як", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherCurrentWindSpeed", 0x3140, MetricCategory.LuaOnly, "weather", "Швидкість вітру", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherCurrentAirQualityLevel", 0x3158, MetricCategory.LuaOnly, "weather", "Рівень якості повітря", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherCurrentChanceOfRain", 0x3160, MetricCategory.LuaOnly, "weather", "Ймовірність опадів", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherCurrentVisibility", 0x3170, MetricCategory.LuaOnly, "weather", "Видимість", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherCurrentDressIndex", 0x3180, MetricCategory.LuaOnly, "weather", "Індекс одягу", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherTomorrowTemperatureMax", 0x3318, MetricCategory.LuaOnly, "weather", "Завтра макс.", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherTomorrowTemperatureMin", 0x3320, MetricCategory.LuaOnly, "weather", "Завтра мін.", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherTomorrowTemperatureMaxFahrenheit", 0x3368, MetricCategory.LuaOnly, "weather", "Завтра макс., °F", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("weatherTomorrowTemperatureMinFahrenheit", 0x3370, MetricCategory.LuaOnly, "weather", "Завтра мін., °F", "Є в таблиці Lua; бінарний рендерер відхиляє"),
            M("dateLunarStringYear", 0x1240, MetricCategory.Unknown, "time", "Місячний календар: рік (рядок)", "Рендерер приймає, що показує, невідомо"),
            M("dateLunarStringMonth", 0x1248, MetricCategory.Unknown, "time", "Місячний календар: місяць (рядок)", "Рендерер приймає, що показує, невідомо"),
            M("dateLunarStringDay", 0x1250, MetricCategory.Unknown, "time", "Місячний календар: день (рядок)", "Рендерер приймає, що показує, невідомо"),
            M("dualtimeIsPM", 0x1420, MetricCategory.Unknown, "time", "Другий пояс: ознака PM", "Рендерер приймає, що показує, невідомо"),
            M("dualtimeStringCity", 0x1438, MetricCategory.Unknown, "time", "Другий пояс: назва міста (рядок)", "Рендерер приймає, що показує, невідомо"),
            M("healthSleepTarget", 0x2828, MetricCategory.Unknown, "health", "Ціль сну", "Рендерер приймає, що показує, невідомо"),
            M("systemStatusVolume", 0x4138, MetricCategory.Unknown, "system", "Гучність", "Рендерер приймає, що показує, невідомо"),
            M("systemSensorCompass", 0x4250, MetricCategory.Unknown, "system", "Компас (напрямок)", "Рендерер приймає, що показує, невідомо"),
            M("systemSensorAtmosphericPressure", 0x4258, MetricCategory.Unknown, "system", "Атмосферний тиск (барометр)", "Рендерер приймає, що показує, невідомо"),
            M("appSportNoFlyTime", 0x5208, MetricCategory.Unknown, "app", "Тренування: показник «NoFly» (значення за назвою не з'ясовано)", "Рендерер приймає, що показує, невідомо"),
            M("appSportNoFlyTimeUnit", 0x5210, MetricCategory.Unknown, "app", "Одиниця для «NoFly»", "Рендерер приймає, що показує, невідомо"),
            M("appSportSitTime", 0x5218, MetricCategory.Unknown, "app", "Час у спокої (сидіння)", "Рендерер приймає, що показує, невідомо"),
            M("appSportSitTimeUnit", 0x5220, MetricCategory.Unknown, "app", "Одиниця часу у спокої", "Рендерер приймає, що показує, невідомо"),
            M("timeHour24H", 0x1130, MetricCategory.Unsupported, "time", "Година у 24-год форматі", "Рендерер для бінарних циферблатів не підтримує"),
            M("dateSexagenaryCycle", 0x1268, MetricCategory.Unsupported, "time", "Китайський 60-річний цикл (стовбури й гілки)", "Рендерер для бінарних циферблатів не підтримує"),
            M("miscIsAM", 0x1308, MetricCategory.Unsupported, "time", "Ознака AM", "Рендерер для бінарних циферблатів не підтримує"),
            M("miscdateDayAfterTomorrow", 0x1338, MetricCategory.Unsupported, "time", "Дата післязавтра", "Рендерер для бінарних циферблатів не підтримує"),
            M("miscdateDayBeforeYestarday", 0x1340, MetricCategory.Unsupported, "time", "Дата позавчора", "Рендерер для бінарних циферблатів не підтримує"),
            M("miscdateTomorrowWeak", 0x1348, MetricCategory.Unsupported, "time", "День тижня завтра", "Рендерер для бінарних циферблатів не підтримує"),
            M("miscdateYestardayWeak", 0x1350, MetricCategory.Unsupported, "time", "День тижня вчора", "Рендерер для бінарних циферблатів не підтримує"),
            M("miscdateDayThreeDaysAgo", 0x1358, MetricCategory.Unsupported, "time", "Дата 3 дні тому", "Рендерер для бінарних циферблатів не підтримує"),
            M("miscdateDayThreeDaysFromNow", 0x1360, MetricCategory.Unsupported, "time", "Дата через 3 дні", "Рендерер для бінарних циферблатів не підтримує"),
            M("healthOxygenSpO2Max", 0x2510, MetricCategory.Unsupported, "health", "SpO2, максимум за добу", "Рендерер для бінарних циферблатів не підтримує"),
            M("healthOxygenSpO2Min", 0x2518, MetricCategory.Unsupported, "health", "SpO2, мінімум за добу", "Рендерер для бінарних циферблатів не підтримує"),
            M("healthPressureMax", 0x2610, MetricCategory.Unsupported, "health", "Стрес, максимум за добу", "Рендерер для бінарних циферблатів не підтримує"),
            M("healthPressureMin", 0x2618, MetricCategory.Unsupported, "health", "Стрес, мінімум за добу", "Рендерер для бінарних циферблатів не підтримує"),
            M("weatherCurrentDrivePlateRestriction", 0x3188, MetricCategory.Unsupported, "weather", "Обмеження руху за номерами авто (Китай)", "Рендерер для бінарних циферблатів не підтримує"),
            M("weatherCurrentAlert", 0x3190, MetricCategory.Unsupported, "weather", "Погодне оповіщення (текст)", "Рендерер для бінарних циферблатів не підтримує"),
            M("weatherCurrentAlertLevel", 0x3198, MetricCategory.Unsupported, "weather", "Рівень погодного оповіщення", "Рендерер для бінарних циферблатів не підтримує"),
            M("weatherCurrentUpdateTime", 0x31A0, MetricCategory.Unsupported, "weather", "Час останнього оновлення погоди", "Рендерер для бінарних циферблатів не підтримує"),
            M("dateMoon", 0x1270, MetricCategory.Unsupported, "time", "Фаза місяця сьогодні", "Рендерер для бінарних циферблатів не підтримує"),
            M("dateMoonTomorrow", 0x1278, MetricCategory.Unsupported, "time", "Фаза місяця завтра", "Рендерер для бінарних циферблатів не підтримує"),
            M("dateMoonAfterTomorrow", 0x1280, MetricCategory.Unsupported, "time", "Фаза місяця післязавтра", "Рендерер для бінарних циферблатів не підтримує"),
            M("dateMoonThreeTomorrow", 0x1288, MetricCategory.Unsupported, "time", "Фаза місяця через 3 дні", "Рендерер для бінарних циферблатів не підтримує"),
            M("dateMoonFourDaysAgo", 0x1290, MetricCategory.Unsupported, "time", "Фаза місяця 4 дні тому", "Рендерер для бінарних циферблатів не підтримує"),
            M("dateMoonFiveDaysAgo", 0x1298, MetricCategory.Unsupported, "time", "Фаза місяця 5 днів тому", "Рендерер для бінарних циферблатів не підтримує"),
            M("dateMoonSixDaysAgo", 0x12A0, MetricCategory.Unsupported, "time", "Фаза місяця 6 днів тому", "Рендерер для бінарних циферблатів не підтримує"),
            M("appSportTrainingStatus", 0x5228, MetricCategory.Unsupported, "app", "Статус тренувань", "Рендерер для бінарних циферблатів не підтримує"),
            M("appSportTrainingLoad", 0x5230, MetricCategory.Unsupported, "app", "Тренувальне навантаження", "Рендерер для бінарних циферблатів не підтримує"),
            M("appSportRecoveryTime", 0x5238, MetricCategory.Unsupported, "app", "Час відновлення після тренування", "Рендерер для бінарних циферблатів не підтримує"),
            M("appSportRunPowerIndex", 0x5240, MetricCategory.Unsupported, "app", "Індекс бігової сили", "Рендерер для бінарних циферблатів не підтримує"),
            M("appSportOxygenUpdateMax", 0x5248, MetricCategory.Unsupported, "app", "Кисневий показник тренувань (VO2max; за назвою, не перевірено)", "Рендерер для бінарних циферблатів не підтримує"),
            M("healthMenstrualCountdown", 0x2D08, MetricCategory.Unsupported, "health", "Відлік до початку циклу (жіноче здоров'я)", "Рендерер для бінарних циферблатів не підтримує"),
            M("weatherTomorrowWeatherFrom", 0x3128, MetricCategory.TableError, "weather", "Хибний запис: ID збігається з «weatherCurrentHumidity»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
            M("weatherTomorrowWeatherTo", 0x3130, MetricCategory.TableError, "weather", "Хибний запис: ID збігається з «weatherCurrentWeather»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
            M("weatherTomorrowWindDirectionFrom", 0x3138, MetricCategory.TableError, "weather", "Хибний запис: ID збігається з «weatherCurrentWindAngle»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
            M("weatherTomorrowWindDirectionTo", 0x3140, MetricCategory.TableError, "weather", "Хибний запис: ID збігається з «weatherCurrentWindSpeed»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
            M("weatherTomorrowWindSpeedFrom", 0x3148, MetricCategory.TableError, "weather", "Хибний запис: ID збігається з «weatherCurrentWindLevel»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
            M("weatherTomorrowWindSpeedTo", 0x3150, MetricCategory.TableError, "weather", "Хибний запис: ID збігається з «weatherCurrentAirQualityIndex»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
            M("weatherTomorrowAirQualityIndex", 0x3158, MetricCategory.TableError, "weather", "Хибний запис: ID збігається з «weatherCurrentAirQualityLevel»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
            M("weatherTomorrowChanceOfRain", 0x3160, MetricCategory.TableError, "weather", "Хибний запис: ID збігається з «weatherCurrentChanceOfRain»", "Прибрати з таблиці (завтрашня погода має власні ID 0x3318…0x3370, і вони лише в Lua)"),
        };

        static readonly Dictionary<string, Metric> byName = All.ToDictionary(m => m.Name);

        public static Metric ByName(string name) => name != null && byName.TryGetValue(name, out var m) ? m : null;

        /// <summary>Метрика за ID (перша не хибна; для аліасів — основна)</summary>
        public static Metric ById(ushort id) =>
            All.Where(m => m.Selectable && m.Id == id).OrderBy(m => m.Name, StringComparer.Ordinal).FirstOrDefault();

        /// <summary>Назва джерела з маніфесту: відома метрика, або число (шістнадцяткове) для невідомого ID.</summary>
        public static Metric ForSource(string source) => ByName(source);

        /// <summary>Підпис невідомого ID: «0x1241»; null, якщо source — не число</summary>
        public static string UnknownIdHex(string source)
        {
            if (string.IsNullOrEmpty(source) || ByName(source) != null) return null;
            foreach (var c in source) if (!Uri.IsHexDigit(c)) return null;
            return "0x" + source.ToUpperInvariant().PadLeft(4, '0');
        }

        public static readonly string[] Groups = { "time", "health", "weather", "system", "app" };

        /// <summary>Українська назва групи (для пошуку)</summary>
        public static string GroupTitleUk(string g)
        {
            switch (g)
            {
                case "time": return "час дата";
                case "health": return "здоров'я";
                case "weather": return "погода";
                case "system": return "система";
                case "app": return "застосунки додатки";
                default: return g;
            }
        }


        /// <summary>Метрику можна вибрати для нового елемента (Lua — ні)</summary>
        public static bool Pickable(Metric m) => m.Category == MetricCategory.Supported || m.Category == MetricCategory.Unknown || m.Category == MetricCategory.Unsupported;

        /// <summary>Перед вибором потрібне попередження («Не перевірено на Band 10» / «Не підтримується»)</summary>
        public static bool NeedsWarning(Metric m) => m.Category == MetricCategory.Unknown || m.Category == MetricCategory.Unsupported;

        /// <summary>Розділи списку вибору. Без пошуку: «підтримуються» відкрито; Lua — лише підпис (елементи не показуються);
        /// невідомі й непідтримувані — лише коли ввімкнені. З пошуком: усі розділи, де є збіги (щоб було видно, чому метрика недоступна).</summary>
        public static List<MetricSection> Sections(string query, bool showUnknown, bool showUnsupported, string group = "")
        {
            bool searching = !string.IsNullOrWhiteSpace(query);
            var found = Search(query).Where(m => group.Length == 0 || m.Group == group).ToList();
            var order = Groups.ToList();
            var res = new List<MetricSection>();
            foreach (var c in new[] { MetricCategory.Supported, MetricCategory.LuaOnly, MetricCategory.Unknown, MetricCategory.Unsupported })
            {
                var items = found.Where(m => m.Category == c).OrderBy(m => order.IndexOf(m.Group)).ToList();
                var sec = new MetricSection { Category = c, Total = In(c).Count() };
                bool show = searching || c == MetricCategory.Supported || c == MetricCategory.LuaOnly
                            || (c == MetricCategory.Unknown && showUnknown) || (c == MetricCategory.Unsupported && showUnsupported);
                if (show && (c != MetricCategory.LuaOnly || searching)) sec.Items = items;
                if (searching && sec.Items.Count == 0) continue;     // розділи без збігів ховаються
                res.Add(sec);
            }
            return res;
        }

        /// <summary>Метрики за категорією, без хибних</summary>
        public static IEnumerable<Metric> In(MetricCategory c) => All.Where(m => m.Category == c);

        /// <summary>Пошук одразу по всіх розділах (без урахування регістра): опис, назва, ID (hex, з 0x і без), група.
        /// Порожній запит — усі вибірні метрики.</summary>
        public static List<Metric> Search(string query)
        {
            var q = (query ?? "").Trim();
            var all = All.Where(m => m.Selectable);
            if (q.Length == 0) return all.ToList();
            var lq = q.ToLowerInvariant();
            string hex = lq.StartsWith("0x") ? lq.Substring(2) : lq;
            bool hexQuery = hex.Length > 0 && hex.All(Uri.IsHexDigit) && (lq.StartsWith("0x") || hex.Length >= 3);
            return all.Where(m =>
                m.Description.ToLowerInvariant().Contains(lq)
                || m.Name.ToLowerInvariant().Contains(lq)
                || m.Group.ToLowerInvariant().Contains(lq)
                || GroupTitleUk(m.Group).Contains(lq)
                || (hexQuery && m.Id.ToString("x4").Contains(hex))).ToList();
        }
    }
}
