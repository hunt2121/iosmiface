// SPDX-License-Identifier: LicenseRef-BandFace
using BandFace.Faces;
using Xunit;

public class SignPresetsTests
{
    [Theory]
    [InlineData("weatherTodayTemperatureMin", true, "°C")]
    [InlineData("weatherTodayTemperatureMaxFahrenheit", true, "°F")]
    [InlineData("systemStatusBattery", false, "%")]
    [InlineData("weatherCurrentHumidity", false, "%")]
    [InlineData("systemSensorFusionAltitude", true, "м")]
    [InlineData("timeHour", false, "")]
    [InlineData("healthStepCount", false, "")]
    [InlineData("healthHeartRate", false, "")]
    [InlineData(null, false, "")]
    public void PresetBySource(string src, bool minus, string unit)
    {
        var p = SignPresets.For(src);
        Assert.Equal(minus, p.Minus); Assert.Equal(unit, p.Unit); Assert.False(p.Dot);
    }
}
