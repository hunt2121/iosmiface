// SPDX-License-Identifier: LicenseRef-BandFace
// Пробні значення джерел для перегляду циферблата. Числа ті самі, що в iOS (SampleData.swift) і Windows (SampleData.cs).
package com.bandface.app.face

import java.util.Calendar
import java.util.GregorianCalendar

object SampleData {
    /** `live` — поточний час і дата */
    fun value(s: String, live: Boolean = false, demo: DemoValues? = null): Int {
        val now = Calendar.getInstance()
        fun digit(v: Int) = if (s.endsWith("High")) v / 10 else if (s.endsWith("Low")) v % 10 else v
        if (s.startsWith("time") || s.startsWith("dualtime")) {
            val real = live || demo?.realTime == true
            val own = demo?.hm
            // другий часовий пояс: години на 3 більше
            val zone = if (s.startsWith("dualtime")) 3 else 0
            return digit(when {
                "Hour" in s -> {
                    val h = ((if (real) now.get(Calendar.HOUR_OF_DAY) else own?.first ?: 9) + zone) % 24
                    if ("12" !in s) h else if (h % 12 == 0) 12 else h % 12
                }
                "Minute" in s -> if (real) now.get(Calendar.MINUTE) else own?.second ?: 55
                "Second" in s -> if (real) now.get(Calendar.SECOND) else 36
                else -> 0
            })
        }
        if (s.startsWith("date")) {
            // день тижня браслет рахує з неділі: 0 — неділя, 6 — субота
            var day = 30; var month = 5; var year = 2026; var week = 6
            val own = demo?.dmy
            val date = if (live || demo?.realDate == true) now else own?.let { GregorianCalendar(it.third, it.second - 1, it.first) }
            if (date != null) {
                day = date.get(Calendar.DAY_OF_MONTH); month = date.get(Calendar.MONTH) + 1; year = date.get(Calendar.YEAR)
                week = date.get(Calendar.DAY_OF_WEEK) - 1
            }
            return when {
                "Week" in s -> week
                "Year" in s -> year % (if ("Low" in s) 100 else 10000)
                "Month" in s -> digit(month)
                "Day" in s -> digit(day)
                else -> 1
            }
        }
        demo?.values?.get(s)?.let { return it }
        defaults[s]?.let { return it }
        val l = s.lowercase()
        return when {
            // звичайний вигляд: «не турбувати» вимкнено, Bluetooth підключено
            "disturb" in l -> 0
            "bluetooth" in l -> 1
            "step" in l -> if ("progress" in l) 71 else 7133
            "heart" in l -> 75
            "battery" in l -> 80
            "calorie" in l -> if ("progress" in l) 46 else 320
            "stand" in l || "sleep" in l -> 7
            "oxygen" in l || "spo" in l -> 98
            "pressure" in l || "stress" in l -> 32
            "temperature" in l || "weather" in l -> 18
            "distance" in l -> 6
            "progress" in l -> 65
            else -> 42
        }
    }

    /** Дільник дробових джерел: км = метри / 1000 */
    fun divisor(source: String): Double = if (source == "healthStepKiloMeter") 1000.0 else 1.0

    private val defaults: Map<String, Int> = mapOf(
        "weatherCurrentSunRiseHour" to 6, "weatherCurrentSunRiseMinute" to 12, "weatherCurrentSunSetHour" to 20, "weatherCurrentSunSetMinute" to 8,
        "weatherCurrentTemperatureFahrenheit" to 64, "weatherTodayTemperatureMax" to 22, "weatherTodayTemperatureMin" to 12,
        "weatherTodayTemperatureMaxFahrenheit" to 72, "weatherTodayTemperatureMinFahrenheit" to 54, "weatherCurrentHumidity" to 55,
        "weatherCurrentPressure" to 1013, "weatherCurrentUVIndex" to 3, "weatherCurrentAirQualityIndex" to 45, "weatherCurrentWindAngle" to 225,
        "weatherCurrentWindLevel" to 3, "healthBloodSystolicPressureMmhg" to 120, "healthBloodDiastolicPressureMmhg" to 80,
        "healthBloodSystolicPressureKpa" to 16, "healthBloodDiastolicPressureKpa" to 11, "healthBloodSugarValue" to 5, "healthExerciseDuration" to 25,
        "healthExerciseTarget" to 30, "healthMiscTodayVitalityValue" to 24, "healthMiscSevenDaysVitalityValue" to 78, "healthStepKiloMeter" to 4941,
        "healthStepTarget" to 10000, "healthHeartRateZone" to 2, "healthHeartRateMin" to 58, "healthHeartRateMax" to 124, "healthCalorieTarget" to 500,
        "healthStandTarget" to 12, "healthExerciseProgress" to 83, "healthStepCountDigit1" to 3, "healthStepCountDigit2" to 3, "healthStepCountDigit3" to 1,
        "healthStepCountDigit4" to 7, "healthStepCountDigit5" to 0, "healthCalorieValueDigit1" to 0, "healthCalorieValueDigit2" to 2,
        "healthCalorieValueDigit3" to 3, "healthCalorieValueDigit4" to 0, "healthCalorieValueDigit5" to 0, "healthStandCountDigit1" to 7,
        "healthStandCountDigit2" to 0, "healthExerciseDurationDigit1" to 5, "healthExerciseDurationDigit2" to 2, "healthExerciseDurationDigit3" to 0,
        "systemStatusCharge" to 0, "systemStatusWifi" to 0, "systemStatusScreenLock" to 0, "systemSensorFusionAltitude" to 120, "appAlarmHour" to 7,
        "appAlarmMinute" to 30, "miscIsPM" to 0, "miscIs24H" to 1,
    )
}
