// SPDX-License-Identifier: LicenseRef-BandFace
// Довідники формату циферблатів (ті самі, що в iOS: FaceCompiler/Tables.swift).
package com.bandface.kit.face

object FaceTables {
    /** Джерела даних */
    val sources: Array<Pair<String, Int>> = arrayOf(
        "timeHour" to 0x1108, "timeHourLow" to 0x1109, "timeHourHigh" to 0x110A, "timeMinute" to 0x1110, "timeMinuteLow" to 0x1111,
        "timeMinuteHigh" to 0x1112, "timeSecond" to 0x1118, "timeSecondLow" to 0x1119, "timeSecondHigh" to 0x111A, "timeCentiSecond" to 0x1120,
        "timeCentiSecondLow" to 0x1121, "timeCentiSecondHigh" to 0x1122, "timeHour12H" to 0x1128, "timeHour24H" to 0x1130, "dateYear" to 0x1208,
        "dateYearDigit1" to 0x1209, "dateYearDigit2" to 0x120A, "dateYearDigit3" to 0x120B, "dateYearDigit4" to 0x120C, "dateMonth" to 0x1210,
        "dateMonthLow" to 0x1211, "dateMonthHigh" to 0x1212, "dateDay" to 0x1218, "dateDayLow" to 0x1219, "dateDayHigh" to 0x121A, "dateWeek" to 0x1220,
        "dateLunarYear" to 0x1228, "dateLunarMonth" to 0x1230, "dateLunarMonthLow" to 0x1231, "dateLunarMonthHigh" to 0x1232, "dateLunarDay" to 0x1238,
        "dateLunarStringYear" to 0x1240, "dateLunarStringMonth" to 0x1248, "dateLunarStringDay" to 0x1250, "dateWeekStringShortCN" to 0x1258,
        "dateWeekStringFullCN" to 0x1259, "dateWeekStringFullPascalEN" to 0x125A, "dateWeekStringFullUpperEN" to 0x125B,
        "dateWeekStringFullLowerEN" to 0x125C, "dateWeekStringShortPascalEN" to 0x125D, "dateWeekStringShortUpperEN" to 0x125E,
        "dateWeekStringShortLowerEN" to 0x125F, "dateMonthStringShortCN" to 0x1260, "dateMonthStringFullPascalEN" to 0x1261,
        "dateMonthStringFullUpperEN" to 0x1262, "dateMonthStringFullLowerEN" to 0x1263, "dateMonthStringShortPascalEN" to 0x1264,
        "dateMonthStringShortUpperEN" to 0x1265, "dateMonthStringShortLowerEN" to 0x1266, "dateSexagenaryCycle" to 0x1268, "miscIsAM" to 0x1308,
        "miscIsPM" to 0x1310, "miscIs24H" to 0x1318, "miscTimeSection" to 0x1320, "miscdateTomorrow" to 0x1330, "miscdateYestarday" to 0x1328,
        "miscdateDayAfterTomorrow" to 0x1338, "miscdateDayBeforeYestarday" to 0x1340, "miscdateTomorrowWeak" to 0x1348, "miscdateYestardayWeak" to 0x1350,
        "miscdateDayThreeDaysAgo" to 0x1358, "miscdateDayThreeDaysFromNow" to 0x1360, "dualtimeHour" to 0x1408, "dualtimeHourLow" to 0x1409,
        "dualtimeHourHigh" to 0x140A, "dualtimeMinute" to 0x1410, "dualtimeMinuteLow" to 0x1411, "dualtimeMinuteHigh" to 0x1412, "dualtimeSecond" to 0x1418,
        "dualtimeSecondLow" to 0x1419, "dualtimeSecondHigh" to 0x141A, "dualtimeIsPM" to 0x1420, "dualtimeHour12H" to 0x1428, "dualtimeHour24H" to 0x1430,
        "dualtimeStringCity" to 0x1438, "dualtimeCity" to 0x1440, "healthStepCount" to 0x2108, "healthStepCountDigit1" to 0x2109,
        "healthStepCountDigit2" to 0x210A, "healthStepCountDigit3" to 0x210B, "healthStepCountDigit4" to 0x210C, "healthStepCountDigit5" to 0x210D,
        "healthStepProgress" to 0x2110, "healthStepKiloMeter" to 0x2118, "healthStepTarget" to 0x2120, "healthHeartRate" to 0x2208,
        "healthHeartRateZone" to 0x2210, "healthHeartRateMin" to 0x2218, "healthHeartRateMax" to 0x2220, "healthCalorieValue" to 0x2308,
        "healthCalorieValueDigit1" to 0x2309, "healthCalorieValueDigit2" to 0x230A, "healthCalorieValueDigit3" to 0x230B,
        "healthCalorieValueDigit4" to 0x230C, "healthCalorieValueDigit5" to 0x230D, "healthCalorieProgress" to 0x2310, "healthCalorieTarget" to 0x2318,
        "healthStandCount" to 0x2408, "healthStandCountDigit1" to 0x2409, "healthStandCountDigit2" to 0x240A, "healthStandProgress" to 0x2410,
        "healthStandTarget" to 0x2418, "healthOxygenSpO2" to 0x2508, "healthOxygenSpO2Max" to 0x2510, "healthOxygenSpO2Min" to 0x2518,
        "healthPressureIndex" to 0x2608, "healthPressureMax" to 0x2610, "healthPressureMin" to 0x2618, "healthBloodDiastolicPressureMmhg" to 0x2708,
        "healthBloodSystolicPressureMmhg" to 0x2710, "healthBloodDiastolicPressureKpa" to 0x2718, "healthBloodSystolicPressureKpa" to 0x2720,
        "healthBloodPressureUnit" to 0x2728, "healthSleepDurationMinute" to 0x2800, "healthSleepDuration" to 0x2808, "healthSleepScore" to 0x2810,
        "healthSleepTargetProgress" to 0x2818, "healthSleepQuality" to 0x2820, "healthSleepTarget" to 0x2828, "healthExerciseDuration" to 0x2908,
        "healthExerciseDurationDigit1" to 0x2909, "healthExerciseDurationDigit2" to 0x290A, "healthExerciseDurationDigit3" to 0x290B,
        "healthExerciseProgress" to 0x2910, "healthExerciseTarget" to 0x2918, "healthEnergyConsumed" to 0x2A08, "healthMiscRecoveryTime" to 0x2B08,
        "healthMiscRunPowerIndex" to 0x2B10, "healthMiscTodayVitalityValue" to 0x2B18, "healthMiscSevenDaysVitalityValue" to 0x2B20,
        "healthBloodSugarValue" to 0x2C08, "healthBloodSugarUpdateTsString" to 0x2C10, "weatherTemperatureUnit" to 0x3108,
        "weatherCurrentTemperatureFeel" to 0x3118, "weatherCurrentTemperature" to 0x3120, "weatherCurrentHumidity" to 0x3128,
        "weatherCurrentWeather" to 0x3130, "weatherCurrentWindAngle" to 0x3138, "weatherCurrentWindSpeed" to 0x3140, "weatherCurrentWindLevel" to 0x3148,
        "weatherCurrentAirQualityIndex" to 0x3150, "weatherCurrentAirQualityLevel" to 0x3158, "weatherCurrentChanceOfRain" to 0x3160,
        "weatherCurrentPressure" to 0x3168, "weatherCurrentVisibility" to 0x3170, "weatherCurrentUVIndex" to 0x3178, "weatherCurrentDressIndex" to 0x3180,
        "weatherCurrentDrivePlateRestriction" to 0x3188, "weatherCurrentAlert" to 0x3190, "weatherCurrentAlertLevel" to 0x3198,
        "weatherCurrentUpdateTime" to 0x31A0, "weatherCurrentWindDirection" to 0x31A8, "weatherCurrentSunRiseHour" to 0x31B0,
        "weatherCurrentSunRiseMinute" to 0x31B8, "weatherCurrentSunSetHour" to 0x31C0, "weatherCurrentSunSetMinute" to 0x31C8,
        "weatherCurrentTemperatureFahrenheit" to 0x31D0, "weatherCurrentSunRise" to 0x31D8, "weatherCurrentSunSet" to 0x31E0,
        "weatherTodayTemperatureMax" to 0x3218, "weatherTodayTemperatureMin" to 0x3220, "weatherTodayTemperatureMaxFahrenheit" to 0x3268,
        "weatherTodayTemperatureMinFahrenheit" to 0x3270, "weatherTomorrowTemperatureMax" to 0x3318, "weatherTomorrowTemperatureMin" to 0x3320,
        "weatherTomorrowTemperatureMaxFahrenheit" to 0x3368, "weatherTomorrowTemperatureMinFahrenheit" to 0x3370, "systemStatusBattery" to 0x4108,
        "systemStatusCharge" to 0x4110, "systemStatusDisturb" to 0x4118, "systemStatusBluetooth" to 0x4120, "systemStatusWifi" to 0x4128,
        "systemStatusScreenLock" to 0x4130, "systemStatusVolume" to 0x4138, "systemSensorFusionAltitude" to 0x4208, "appAlarmHour" to 0x5108,
        "appAlarmMinute" to 0x5110, "systemSensorCompass" to 0x4250, "systemSensorAtmosphericPressure" to 0x4258, "appSportNoFlyTime" to 0x5208,
        "appSportNoFlyTimeUnit" to 0x5210, "appSportSitTime" to 0x5218, "appSportSitTimeUnit" to 0x5220, "dateMoon" to 0x1270, "dateMoonTomorrow" to 0x1278,
        "dateMoonAfterTomorrow" to 0x1280, "dateMoonThreeTomorrow" to 0x1288, "dateMoonFourDaysAgo" to 0x1290, "dateMoonFiveDaysAgo" to 0x1298,
        "dateMoonSixDaysAgo" to 0x12A0, "appSportTrainingStatus" to 0x5228, "appSportTrainingLoad" to 0x5230, "appSportRecoveryTime" to 0x5238,
        "appSportRunPowerIndex" to 0x5240, "appSportOxygenUpdateMax" to 0x5248, "healthMenstrualCountdown" to 0x2D08,
    )
    /** Застосунки, які відкриває віджет */
    val jumpApps: Array<Pair<String, Int>> = arrayOf(
        "pressure" to 0x03, "breath" to 0x04, "heartrate" to 0x05, "sleep" to 0x0C, "SpO2" to 0x0E, "sport" to 0x0F, "activities" to 0x13, "media" to 0x15,
        "settings" to 0x16, "compass" to 0x18, "flashlight" to 0x1A, "calendar" to 0x1B, "remoteCamera" to 0x1C, "sportsRecord" to 0x1D, "alipay" to 0x1E,
        "womenHealth" to 0x1F, "chronograph" to 0x20, "weather" to 0x21, "phone" to 0x23, "wxpay" to 0x25, "timer" to 0x26, "findPhone" to 0x27,
        "alarm" to 0x28, "recorder" to 0x29, "barometer" to 0x2A, "nfcCard" to 0x2B, "voiceAssistant" to 0x2D, "contact" to 0x2E, "sportsCourse" to 0x2F,
        "temperature" to 0x30, "share" to 0x31, "bloodPressure" to 0x34, "ECG" to 0x35, "vitalityValue" to 0x36, "jsApplication" to 0x37,
        "luaApplication" to 0x38, "trainingStatus" to 0x39, "tomato" to 0x3A, "worldclock" to 0x3B, "todo" to 0x3C, "miJia" to 0x3F, "glucose" to 0x42,
        "sms" to 0x46, "perpetualcalendar" to 0x45, "amap" to 0x47, "intercom" to 0x4E, "navigation" to 0x48, "research" to 0x51, "wechat" to 0xFF,
    )
    /** Віджети застосунків */
    val appWidgets: Array<Pair<String, Int>> = arrayOf(
        "heartRateRectangleDark" to 0x1092, "WidgetSubType_HEART_RATE_DARK_RECT_SPLASH" to 0x1092, "heartRateRectangleLight" to 0x1192,
        "WidgetSubType_HEART_RATE_LIGHT_RECT_SPLASH" to 0x1192, "fitnessRectangleLightStand" to 0x0D94, "WidgetSubType_FITNESS_LIGHT_RECT_STAND" to 0x0D94,
        "fitnessRectangleDarkStand" to 0x0C94, "WidgetSubType_FITNESS_DARK_RECT_STAND" to 0x0C94, "weatherRectangleDarkHourly" to 0x2893,
        "WidgetSubType_WEATHER_DARK_RECT_HOURLY" to 0x2893, "weatherRectangleLightHourly" to 0x2993, "WidgetSubType_WEATHER_LIGHT_RECT_HOURLY" to 0x2993,
        "weatherRectangleDarkSun" to 0x2894, "WidgetSubType_WEATHER_DARK_RECT_SUN" to 0x2894, "weatherRectangleLightSun" to 0x2994,
        "WidgetSubType_WEATHER_LIGHT_RECT_SUN" to 0x2994, "calenderRectangleDarkNext" to 0x4891, "WidgetSubType_CALENDAR_DARK_RECT_NEXT" to 0x4891,
        "calenderRectangleLightNext" to 0x4991, "WidgetSubType_CALENDAR_LIGHT_RECT_NEXT" to 0x4991, "fitnessRectangleDarkActivity" to 0x0C95,
        "WidgetSubType_FITNESS_DARK_RECT_ACTIVITY" to 0x0C95, "fitnessRectangleDarkStep" to 0x0C92, "WidgetSubType_FITNESS_DARK_RECT_STEP" to 0x0C92,
        "fitnessRectangleDarkCalorie" to 0x0C93, "WidgetSubType_FITNESS_DARK_RECT_CALORIE" to 0x0C93, "WidgetSubType_SLEEP_DARK_RECT_LONG" to 0x2092,
        "WidgetSubType_FITNESS_DARK_RECT_VITALITY" to 0x0C91, "WidgetSubType_FITNESS_DARK_SQUARE_VITALITY" to 0x0C81,
        "WidgetSubType_SLEEP_DARK_RECT_RESULT" to 0x2091, "WidgetSubType_SLEEP_DARK_RECT_STRUCTURE" to 0x2093,
        "WidgetSubType_WEATHER_DARK_RECT_WEEK" to 0x2892, "WidgetSubType_WEATHER_DARK_RECT_HOURLY_2" to 0x2895,
        "WidgetSubType_WEATHER_DARK_RECT_HOURLY_3" to 0x2896, "WidgetSubType_WEATHER_LIGHT_RECT_WEEK" to 0x2992,
        "WidgetSubType_BLOOD_OXYGEN_DARK_RECT_SPLASH" to 0x1C92, "WidgetSubType_PRESSURE_DARK_RECT_LINE" to 0x1893,
        "WidgetSubType_PRESSURE_DARK_RECT_SPLASH" to 0x1892, "WidgetSubType_CALENDAR_LIGHT_SQUARE_NEXT" to 0x4981,
        "WidgetSubType_CALENDAR_DARK_CIRCLE_DAY" to 0x48A2, "WidgetSubType_TIME_KEEPING_DARK_SQUARE_ENTRY" to 0x4481,
    )
    /** Шрифти браслета */
    val fontIds: Array<Pair<String, Int>> = arrayOf(
        "misanslatin" to 0, "misansw" to 1, "misanstc" to 2, "misans" to 3, "misansf" to 4, "notosans" to 5,
    )
    /** Товщини шрифтів */
    val fontWeights: Array<Pair<String, Int>> = arrayOf(
        "bold" to 0, "demibold" to 1, "extralight" to 2, "heavy" to 3, "light" to 4, "medium" to 5, "normal" to 6, "regular" to 7, "semibold" to 8,
        "thin" to 9,
    )
    /** Мови перекладів за номером біта */
    val languages: Array<String> = arrayOf(
        "en_US", "zh_CN", "zh_TW", "ja_JP", "es_ES", "fr_FR", "de_DE", "ru_RU", "pt_BR", "pt_PT", "it_IT", "ko_KR", "tr_TR", "nl_NL", "th_TH", "sv_SE",
        "da_DK", "vi_VN", "nb_NO", "pl_PL", "fi_FI", "in_ID", "el_GR", "ro_RO", "cs_CZ", "uk_UA", "hu_HU", "sk_SK", "zh_HK", "iw_IL", "ar_EG",
    )

    // кілька назв на один номер — перша за абеткою
    private fun byId(t: Array<Pair<String, Int>>): Map<Int, String> =
        HashMap<Int, String>().also { m -> t.sortedBy { it.first }.forEach { (n, v) -> m.putIfAbsent(v, n) } }

    private val sourceById = byId(sources)
    val jumpById = byId(jumpApps)
    val appWidgetById = byId(appWidgets)
    val fontIdById = byId(fontIds)
    val fontWeightById = byId(fontWeights)
    fun sourceName(id: Int): String = sourceById[id] ?: "%04X".format(id)
}
