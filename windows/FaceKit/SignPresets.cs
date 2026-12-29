// SPDX-License-Identifier: LicenseRef-BandFace
// «Авто за джерелом»: які знаки й яку одиницю пропонувати числу за джерелом даних (мінус у наборі цифр, крапка, одиниця після числа).

namespace BandFace.Faces
{
    public struct SignPreset
    {
        public bool Minus, Dot; public string Unit;
        public SignPreset(bool minus, bool dot, string unit) { Minus = minus; Dot = dot; Unit = unit; }
    }

    public static class SignPresets
    {
        public static SignPreset For(string source)
        {
            switch (source ?? "")
            {
                case "weatherTodayTemperatureMax": case "weatherTodayTemperatureMin": case "weatherCurrentTemperature":
                    return new SignPreset(true, false, "°C");
                case "weatherTodayTemperatureMaxFahrenheit": case "weatherTodayTemperatureMinFahrenheit": case "weatherCurrentTemperatureFahrenheit":
                    return new SignPreset(true, false, "°F");
                case "systemStatusBattery": case "weatherCurrentHumidity": case "healthStepProgress": case "healthCalorieProgress": case "healthStandProgress":
                    return new SignPreset(false, false, "%");
                case "systemSensorFusionAltitude":
                    return new SignPreset(true, false, "м");
                default:
                    return new SignPreset(false, false, "");
            }
        }
    }
}
