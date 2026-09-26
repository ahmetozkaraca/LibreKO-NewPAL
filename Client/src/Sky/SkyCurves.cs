using Godot;

namespace LibreKO;

public static class SkyCurves
{
    public const float SunPeakAltitudeDeg = 60f;
    public const float SunriseFraction = 0.25f;
    public const float SolarNoonFraction = 0.5f;
    public const float SunsetFraction = 0.75f;
    public const float FullCircleDeg = 360f;
    public const float AzimuthOffsetDeg = 20f;
    public const float MoonOppositionDeg = 180f;
    public const float MoonPeakElevationDeg = 22f;
    public const float MoonRiseCurve = 0.45f;
    public const float MoonRiseBandDeg = 8f;
    public const float TwilightLowDeg = -6f;
    public const float TwilightSpanDeg = 12f;
    public const float SunHiddenBelowDeg = -3f;
    public const float MoonVisibleAbove = 0.002f;
    public const float DaylightAltitudeDeg = 3f;
    public const float StarAltitudeDeg = -5f;
    public const float StarBandMinDeg = 1f;
    public const float GoldPeakAltitudeDeg = 0f;
    public const float GoldRiseSpanDeg = 14f;
    public const float GoldFallSpanDeg = 17f;
    public const float GoldStrength = 0.62f;
    public const float GoldOvercastDim = 0.9f;
    public const float WindyOvercast = 0.5f;
    public const float RainyOvercast = 0.95f;
    public const float SnowOvercast = 0.7f;
    public const float StormTintFloor = 0.55f;
    public const float OvercastCloudTopShade = 0.6f;
    public const float StormSkyEnergy = 0.72f;
    public const float StormAmbientDim = 0.5f;
    public const float OvercastAmbientDim = 0.3f;
    public const float FlashSkyEnergy = 1.3f;
    public const float FlashAmbient = 1.6f;
    public const float FillGoldTint = 0.3f;
    public const float FlashVisible = 0.001f;
    public const float SunBlockTint = 0.35f;
    public const float SunDayEnergy = 1.5f;
    public const float StormSunDim = 0.9f;
    public const float OvercastSunDim = 0.75f;
    public const float OvercastShineDim = 0.85f;
    public const float StormMoonDim = 0.7f;
    public const float OvercastMoonDim = 0.5f;
    public const float OvercastSunDiscDim = 0.95f;
    public const float OvercastStarDim = 0.8f;
    public const float StormFogDensity = 0.02f;
    public const float OvercastFogDensity = 0.012f;
    public const float StormHaze = 1f;
    public const float PrecipHeight = 16f;
    public const float GustBase = 0.28f;
    public const float GustSlowAmp = 0.12f;
    public const float GustSlowRate = 0.6f;
    public const float GustFastAmp = 0.07f;
    public const float GustFastRate = 1.7f;
    public const float GustFastPhase = 1f;
    public const float RainGravity = 75f;
    public const float WetnessRate = 0.4f;
    public const float FlashDecayRate = 4f;
    public const float BoltStrongChance = 0.35f;
    public const float BoltStrong = 1f;
    public const float BoltWeak = 0.6f;
    public const float BoltMinGap = 5f;
    public const float BoltGapRange = 9f;

    public static readonly Color SunBlockColor = new(0.74f, 0.80f, 0.93f);
    public static readonly Color NightFill = new(0.40f, 0.46f, 0.62f);
    public static readonly Color DayFill = new(0.62f, 0.64f, 0.68f);
    public static readonly Color GoldHorizon = new(0.95f, 0.45f, 0.18f);
    public static readonly Color NightFogAlbedo = new(0.16f, 0.18f, 0.24f);
    public static readonly Color DayFogAlbedo = new(0.92f, 0.90f, 0.86f);

    public static float Wrap(float dayFrac) => dayFrac - Mathf.Floor(dayFrac);

    public static float SolarFraction(float clockFrac, float nightAltitude)
    {
        float dark = Mathf.Asin(Mathf.Clamp(-nightAltitude / SunPeakAltitudeDeg, 0f, 1f)) / Mathf.Tau;
        float dawnDark = SunriseFraction - dark, duskDark = SunsetFraction + dark;
        float t = Wrap(clockFrac);
        if (t < DayClock.NightEnds)
            return Wrap(Mathf.Lerp(duskDark, 1f + dawnDark, t / DayClock.NightEnds));
        if (t < DayClock.DayStarts)
            return Mathf.Lerp(dawnDark, SunriseFraction, Mathf.InverseLerp(DayClock.NightEnds, DayClock.DayStarts, t));
        if (t < DayClock.Noon)
            return Mathf.Lerp(SunriseFraction, SolarNoonFraction, Mathf.InverseLerp(DayClock.DayStarts, DayClock.Noon, t));
        if (t < DayClock.DayEnds)
            return Mathf.Lerp(SolarNoonFraction, SunsetFraction, Mathf.InverseLerp(DayClock.Noon, DayClock.DayEnds, t));
        return Mathf.Lerp(SunsetFraction, duskDark, Mathf.InverseLerp(DayClock.DayEnds, 1f, t));
    }

    public static float SunAltitude(float dayFrac) =>
        Mathf.Sin((dayFrac - SunriseFraction) * Mathf.Tau) * SunPeakAltitudeDeg;

    public static float Azimuth(float dayFrac) => dayFrac * FullCircleDeg + AzimuthOffsetDeg;

    public static float MoonAltitude(float sunAltDeg) =>
        MoonPeakElevationDeg * Mathf.Pow(Mathf.Clamp(-sunAltDeg / SunPeakAltitudeDeg, 0f, 1f), MoonRiseCurve);

    public static float Day(float sunAltDeg) =>
        Mathf.Clamp((sunAltDeg - TwilightLowDeg) / TwilightSpanDeg, 0f, 1f);

    public static float Overcast(Weather weather) => weather switch
    {
        Weather.Windy => WindyOvercast,
        Weather.Rainy => RainyOvercast,
        Weather.Snow => SnowOvercast,
        _ => 0f,
    };

    public static float Ambient(float sunAltDeg, float nightAltitude) =>
        Mathf.SmoothStep(nightAltitude, DaylightAltitudeDeg, sunAltDeg);

    public static Color Fill(float ambient, float gold) =>
        NightFill.Lerp(DayFill, ambient).Lerp(GoldHorizon, gold * FillGoldTint);

    public static float Stars(float sunAltDeg, float nightAltitude) =>
        1f - Mathf.SmoothStep(nightAltitude, Mathf.Min(StarAltitudeDeg, nightAltitude + StarBandMinDeg), sunAltDeg);

    public static float Gold(float sunAltDeg)
    {
        float span = sunAltDeg >= GoldPeakAltitudeDeg ? GoldRiseSpanDeg : GoldFallSpanDeg;
        float w = Mathf.Clamp(1f - Mathf.Abs(sunAltDeg - GoldPeakAltitudeDeg) / span, 0f, 1f);
        return w * w * (3f - 2f * w) * GoldStrength;
    }

    public static Vector3 Direction(float azimuthDeg, float altitudeDeg)
    {
        float a = Mathf.DegToRad(azimuthDeg), e = Mathf.DegToRad(altitudeDeg);
        float ce = Mathf.Cos(e);
        return new Vector3(Mathf.Sin(a) * ce, Mathf.Sin(e), Mathf.Cos(a) * ce);
    }

    public static Vector3 LightRotationDeg(float altitudeDeg, float azimuthDeg) => new(-altitudeDeg, azimuthDeg, 0f);

    public static Vector3 LightForward(Vector3 rotationDeg) =>
        Basis.FromEuler(new Vector3(
            Mathf.DegToRad(rotationDeg.X), Mathf.DegToRad(rotationDeg.Y), Mathf.DegToRad(rotationDeg.Z))).Z.Normalized();

    public static float Gust(float time) =>
        GustBase + GustSlowAmp * Mathf.Sin(time * GustSlowRate) + GustFastAmp * Mathf.Sin(time * GustFastRate + GustFastPhase);
}
