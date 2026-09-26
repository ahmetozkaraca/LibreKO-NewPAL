using Godot;
using Xunit;

namespace LibreKO.Tests;

public class SkyCurvesTests
{
    private const float NightAltitude = -22f;

    [Fact]
    public void SunPeaksAtNoonAndHidesAtMidnight()
    {
        Assert.Equal(SkyCurves.SunPeakAltitudeDeg, SkyCurves.SunAltitude(DayClock.Noon), 3);
        Assert.Equal(-SkyCurves.SunPeakAltitudeDeg, SkyCurves.SunAltitude(0f), 3);
        Assert.Equal(0f, SkyCurves.SunAltitude(SkyCurves.SunriseFraction), 3);
    }

    [Fact]
    public void NightIsFullyDarkOnlyFromMidnightToFour()
    {
        float Sun(int hour, int minute = 0) =>
            SkyCurves.SunAltitude(SkyCurves.SolarFraction(DayClock.FromServer(hour, minute), NightAltitude));

        Assert.Equal(NightAltitude, Sun(0), 2);
        Assert.Equal(-SkyCurves.SunPeakAltitudeDeg, Sun(2), 2);
        Assert.Equal(NightAltitude, Sun(4), 2);
        Assert.Equal(0f, Sun(6), 2);
        Assert.Equal(SkyCurves.SunPeakAltitudeDeg, Sun(12), 2);
        Assert.Equal(0f, Sun(21), 2);
        Assert.Equal(0f, SkyCurves.Ambient(Sun(1), NightAltitude));
        Assert.Equal(0f, SkyCurves.Ambient(Sun(3, 59), NightAltitude), 3);
        Assert.True(SkyCurves.Ambient(Sun(23, 30), NightAltitude) > 0f);
        Assert.True(SkyCurves.Ambient(Sun(4, 30), NightAltitude) > 0f);
        Assert.Equal(1f, SkyCurves.Ambient(Sun(18), NightAltitude));
    }

    [Fact]
    public void MoonRisesOnlyWhenTheSunIsDown()
    {
        Assert.Equal(0f, SkyCurves.MoonAltitude(30f));
        Assert.Equal(SkyCurves.MoonPeakElevationDeg, SkyCurves.MoonAltitude(-SkyCurves.SunPeakAltitudeDeg), 3);
    }

    [Fact]
    public void DayAndAmbientSpanTwilight()
    {
        Assert.Equal(0f, SkyCurves.Day(-30f));
        Assert.Equal(1f, SkyCurves.Day(30f));
        Assert.Equal(0f, SkyCurves.Ambient(NightAltitude - 1f, NightAltitude));
        Assert.Equal(1f, SkyCurves.Ambient(10f, NightAltitude));
        Assert.Equal(1f, SkyCurves.Stars(-40f, NightAltitude));
        Assert.Equal(0f, SkyCurves.Stars(0f, NightAltitude));
    }

    [Fact]
    public void FillLightBrightensWithTheDayAndWarmsAtSunset()
    {
        Assert.Equal(SkyCurves.NightFill, SkyCurves.Fill(0f, 0f));
        Assert.Equal(SkyCurves.DayFill, SkyCurves.Fill(1f, 0f));
        Assert.True(SkyCurves.Fill(1f, 0f).Luminance > SkyCurves.Fill(0f, 0f).Luminance);
        var sunset = SkyCurves.Fill(1f, SkyCurves.GoldStrength);
        Assert.True(sunset.R - sunset.B > SkyCurves.DayFill.R - SkyCurves.DayFill.B);
    }

    [Fact]
    public void GoldPeaksAtTheHorizon()
    {
        Assert.Equal(SkyCurves.GoldStrength, SkyCurves.Gold(SkyCurves.GoldPeakAltitudeDeg), 4);
        Assert.Equal(0f, SkyCurves.Gold(40f));
        Assert.Equal(0f, SkyCurves.Gold(-40f));
    }

    [Fact]
    public void OvercastFollowsWeather()
    {
        Assert.Equal(0f, SkyCurves.Overcast(Weather.Sunny));
        Assert.True(SkyCurves.Overcast(Weather.Rainy) > SkyCurves.Overcast(Weather.Windy));
    }

    [Fact]
    public void LightForwardMatchesNodeRotation()
    {
        var rotation = SkyCurves.LightRotationDeg(30f, 90f);
        var expected = Basis.FromEuler(new Vector3(Mathf.DegToRad(-30f), Mathf.DegToRad(90f), 0f)).Z.Normalized();
        Assert.True(SkyCurves.LightForward(rotation).IsEqualApprox(expected));
        Assert.Equal(1f, SkyCurves.Direction(45f, 20f).Length(), 4);
    }

    [Fact]
    public void ClockWrapsAndFormats()
    {
        Assert.Equal(0.25f, DayClock.FromServer(6, 0), 5);
        Assert.Equal(6 * DayClock.MinutesPerHour, DayClock.MinuteOfDay(0.25f));
        Assert.Equal("06:00", DayClock.TimeText(DayClock.MinuteOfDay(0.25f)));
        Assert.True(DayClock.IsDay(DayClock.Noon));
        Assert.True(DayClock.IsDay(DayClock.FromServer(20, 0)));
        Assert.False(DayClock.IsDay(DayClock.FromServer(22, 0)));
        float wrapped = DayClock.Advance(0.99f, DayClock.CycleSeconds * 0.02);
        Assert.Equal(0.01f, wrapped, 4);
    }

    [Fact]
    public void WireWeatherMapsToSky()
    {
        Assert.Equal(Weather.Rainy, DayClock.FromWire(DayClock.WireLeafRain));
        Assert.Equal(Weather.Snow, DayClock.FromWire(DayClock.WireSnow));
        Assert.Equal(Weather.Windy, DayClock.FromWire(DayClock.WireLeaves));
        Assert.Equal(Weather.Sunny, DayClock.FromWire(0));
        Assert.Equal("Rain", DayClock.WeatherText(Weather.Rainy));
    }
}
