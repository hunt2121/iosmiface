// SPDX-License-Identifier: LicenseRef-BandFace
// «Авто за джерелом»: які знаки й яку одиницю пропонувати числу за джерелом даних.

struct SignPreset: Equatable {
    var minus: Bool, dot: Bool, unit: String
}

enum SignPresets {
    static func forSource(_ source: String) -> SignPreset {
        switch source {
        case "weatherTodayTemperatureMax", "weatherTodayTemperatureMin", "weatherCurrentTemperature":
            return SignPreset(minus: true, dot: false, unit: "°C")
        case "weatherTodayTemperatureMaxFahrenheit", "weatherTodayTemperatureMinFahrenheit", "weatherCurrentTemperatureFahrenheit":
            return SignPreset(minus: true, dot: false, unit: "°F")
        case "systemStatusBattery", "weatherCurrentHumidity", "healthStepProgress", "healthCalorieProgress", "healthStandProgress":
            return SignPreset(minus: false, dot: false, unit: "%")
        case "systemSensorFusionAltitude":
            return SignPreset(minus: true, dot: false, unit: "м")
        default:
            return SignPreset(minus: false, dot: false, unit: "")
        }
    }
}
