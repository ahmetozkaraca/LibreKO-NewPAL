using Godot;

namespace LibreKO;

public enum Weather { Sunny, Windy, Rainy, Snow }

public partial class Sky : Node3D
{
    private WorldEnvironment _we = null!;
    private Godot.Environment _env = null!;
    private ShaderMaterial _skyMat = null!;
    private DirectionalLight3D _sun = null!;
    private DirectionalLight3D _moon = null!;
    private GpuParticles3D _rain = null!;
    private GpuParticles3D _snow = null!;

    private float _t;
    private float _wetTarget;
    private bool _storm;
    private Weather _lastWeather = Weather.Sunny;
    private float _flash;
    private float _nextBolt = 5f;
    private bool _precipAllowed = true;
    public float Wetness { get; private set; }
    public float SunShine { get; private set; }

    public float NightAmbient = 0.08f;
    public float NightSkyEnergy = 0.10f;
    public float NightMoonEnergy = 1.1f;
    public float MoonCloudBlock = 0.35f;
    public float NightAltitude = -22f;
    public float VolFogDensity = 0.003f;

    private static readonly Color NightTop = new(0.015f, 0.025f, 0.06f);
    private static readonly Color DayTop = new(0.24f, 0.42f, 0.72f);
    private static readonly Color NightHorizon = new(0.04f, 0.05f, 0.10f);
    private static readonly Color DayHorizon = new(0.78f, 0.80f, 0.82f);
    private static readonly Color GoldHorizon = new(0.95f, 0.45f, 0.18f);
    private static readonly Color Overcast = new(0.46f, 0.48f, 0.52f);
    private static readonly Color StormTop = new(0.10f, 0.11f, 0.14f);
    private static readonly Color StormHorizon = new(0.20f, 0.21f, 0.24f);
    private static readonly Color SunDayColor = new(1.0f, 0.96f, 0.86f);
    private static readonly Color SunGoldColor = new(1.0f, 0.55f, 0.30f);
    private static readonly Color MoonLightHigh = new(0.55f, 0.66f, 0.95f);
    private static readonly Color MoonLightLow = new(1.00f, 0.72f, 0.46f);
    private static readonly Color MoonDiscHigh = new(0.94f, 0.95f, 1.00f);
    private static readonly Color MoonDiscLow = new(1.00f, 0.84f, 0.66f);

    private const float SunAngularClear = 1.2f;
    private const float SunAngularOvercast = 2.4f;
    private const float MoonAngularRadius = 0.075f;
    private const float MoonDiscBrightness = 1.75f;
    private const float MoonHaloStrength = 0.30f;
    private const float MoonOvercastHaze = 0.6f;

    private const double UsPerSecond = 1_000_000.0;
    private const int RainAmount = 2200;
    private const int SnowAmount = 700;
    private const float BaseContrast = 1.12f;
    private const float BaseBrightness = 1.0f;
    private const string MoonTexPath = "res://assets/sky/moon.png";
    private const float FogFullDensity = 1f;
    private const double UniformInterval = 0.25;
    private const float UniformJump = 0.25f;
    private const float ColorEpsilon = 0.002f;
    private const float DirectionEpsilon = 0.0005f;
    private const float AngleEpsilonDeg = 0.001f;
    private const float ExactEpsilon = 0f;

    private enum Slot
    {
        MoonDir, MoonDisc, MoonTint, SkyTop, SkyHorizon, SkyEnergy, SunTint, SunDisc, Stars, SunDir,
        CloudScale, CloudHeight, CloudDensity, CloudLit, CloudDark, Cirrus,
        SunRotation, SunColor, SunEnergy, SunAngular, MoonColor, MoonEnergy,
        AmbientEnergy, FogDensity, FogLight, FogAlbedo, RainFall, Count,
    }

    private static class Uniforms
    {
        public static readonly StringName[] Names =
        {
            "moon_dir", "moon_disc", "moon_tint", "sky_top", "sky_horizon", "sky_energy", "sun_tint", "sun_disc",
            "star_amount", "sun_dir", "cloud_scale", "cloud_height", "cloud_density", "cloud_lit", "cloud_dark",
            "cirrus_amount",
        };

        public static readonly StringName CloudTex = "cloud_tex";
    }

    private bool _sunShown = true;
    private bool _moonShown = true;
    private bool _rainOn;
    private bool _snowOn;
    private double _lastTickAt = double.NaN;
    private ParticleProcessMaterial _rainMotion = null!;

    private readonly UniformGate _gate = new((int)Slot.Count, UniformInterval, UniformJump);
    private bool _pcss;
    private FogShape _fog;


    public override void _Ready()
    {
        _skyMat = Shaders.Material("sky");
        _skyMat.SetShaderParameter("sky_top", DayTop);
        _skyMat.SetShaderParameter("sky_horizon", DayHorizon);
        _skyMat.SetShaderParameter("ground_horizon", new Color(0.70f, 0.66f, 0.58f));
        _skyMat.SetShaderParameter("ground_bottom", new Color(0.34f, 0.34f, 0.32f));
        _skyMat.SetShaderParameter("moon_tex", ResourceLoader.Load<Texture2D>(MoonTexPath));
        _skyMat.SetShaderParameter("moon_size", MoonAngularRadius);
        _skyMat.SetShaderParameter("moon_bright", MoonDiscBrightness);
        _skyMat.SetShaderParameter("moon_halo", MoonHaloStrength);
        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Godot.Sky
            {
                SkyMaterial = _skyMat,
                ProcessMode = Godot.Sky.ProcessModeEnum.Incremental,
                RadianceSize = Godot.Sky.RadianceSizeEnum.Size128,
            },
            AmbientLightSource = Godot.Environment.AmbientSource.Bg,
            AmbientLightSkyContribution = 1.0f,
            AmbientLightEnergy = 1.0f,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapWhite = 6.0f,
            SsaoRadius = 1.5f,
            SsaoIntensity = 2.0f,
            SsilEnabled = false,
            GlowIntensity = 0.7f,
            GlowStrength = 1.0f,
            GlowBloom = 0.05f,
            GlowHdrThreshold = 1.0f,
            GlowHdrLuminanceCap = 1.25f,
            VolumetricFogDensity = 0.003f,
            VolumetricFogAlbedo = new Color(0.92f, 0.90f, 0.86f),
            VolumetricFogAmbientInject = 0.0f,
            VolumetricFogLength = 512f,
            SsrEnabled = false,
            SsrMaxSteps = 24,
            SsrFadeIn = 0.2f,
            SsrFadeOut = 1.5f,
            SsrDepthTolerance = 0.3f,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Depth,
            FogDensity = FogFullDensity,
            FogAerialPerspective = 0.18f,
            FogSkyAffect = 0.1f,
            AdjustmentEnabled = true,
            AdjustmentBrightness = BaseBrightness,
            AdjustmentContrast = BaseContrast,
            AdjustmentSaturation = 1.18f,
        };
        _we = new WorldEnvironment { Environment = _env };
        AddChild(_we);

        _sun = new DirectionalLight3D
        {
            LightColor = SunDayColor,
            LightEnergy = 1.35f,
            ShadowBias = 0.04f,
            ShadowNormalBias = 2.8f,
            DirectionalShadowFadeStart = 0.8f,
        };
        AddChild(_sun);

        _moon = new DirectionalLight3D
        {
            LightColor = MoonLightHigh,
            LightEnergy = 0f,
            ShadowBias = 0.05f,
            DirectionalShadowMaxDistance = 500f,
        };
        AddChild(_moon);

        _rain = BuildPrecip(rain: true);
        _snow = BuildPrecip(rain: false);
        _rainMotion = (ParticleProcessMaterial)_rain.ProcessMaterial;
        AddChild(_rain);
        AddChild(_snow);

        ApplyGraphics();
        Config.ToneChanged += ApplyTone;
    }

    private bool _shadowsSkipped, _ssaoSkipped;

    private void ApplyBisect()
    {
        if (Perf.SkipShadows != _shadowsSkipped)
        {
            _shadowsSkipped = Perf.SkipShadows;
            _sun.ShadowEnabled = Config.Shadows && !_shadowsSkipped;
        }
        if (Perf.SkipSsao != _ssaoSkipped && _env != null)
        {
            _ssaoSkipped = Perf.SkipSsao;
            ApplyAmbientOcclusion();
        }
    }

    private void Simulate(float dt)
    {
        ApplyBisect();
        _t += dt;
        Wetness = Mathf.MoveToward(Wetness, _wetTarget, dt * SkyCurves.WetnessRate);
        ProcessClouds(dt);

        if (_storm)
        {
            _nextBolt -= dt;
            if (_nextBolt <= 0f)
            {
                _flash = GD.Randf() < SkyCurves.BoltStrongChance ? SkyCurves.BoltStrong : SkyCurves.BoltWeak;
                _nextBolt = SkyCurves.BoltMinGap + GD.Randf() * SkyCurves.BoltGapRange;
            }
        }
        _flash = Mathf.MoveToward(_flash, 0f, dt * SkyCurves.FlashDecayRate);
    }

    private const string DepthPrepassSetting = "rendering/driver/depth_prepass/enable";

    private void ApplyAmbientOcclusion()
    {
        bool ssao = Config.Ssao && !Perf.SkipSsao;
        _env.SsaoEnabled = ssao;
        ProjectSettings.SetSetting(DepthPrepassSetting, ssao);
    }

    public void ApplyGraphics()
    {
        if (_env == null) return;
        ApplyAmbientOcclusion();
        _env.GlowEnabled = Config.Bloom;
        _env.VolumetricFogEnabled = Config.VolumetricFog;
        CloudsEnabled = Config.Clouds;
        var tier = GraphicsPresets.Shadows(Config.ShadowLevel);
        _sun.ShadowEnabled = Config.Shadows;
        _sun.DirectionalShadowMode = tier.Splits switch
        {
            1 => DirectionalLight3D.ShadowMode.Orthogonal,
            2 => DirectionalLight3D.ShadowMode.Parallel2Splits,
            _ => DirectionalLight3D.ShadowMode.Parallel4Splits,
        };
        _sun.DirectionalShadowBlendSplits = tier.Splits > 1;
        _sun.DirectionalShadowMaxDistance = Config.ShadowDistance;
        _sun.ShadowBlur = tier.Blur;
        _pcss = tier.Pcss;
        _moon.ShadowEnabled = false;
        var radiance = GraphicsRules.Radiance(Config.Graphics.Textures);
        if (_env.Sky.RadianceSize != radiance) _env.Sky.RadianceSize = radiance;
        ApplyTone();
        ApplyWeatherDensity();
    }

    public override void _ExitTree() => Config.ToneChanged -= ApplyTone;

    private void ApplyTone()
    {
        _env.AdjustmentBrightness = BaseBrightness * Config.Brightness;
        _env.AdjustmentContrast = BaseContrast * Config.Contrast;
    }

    private void ApplyWeatherDensity()
    {
        float density = Config.WeatherDensity;
        _precipAllowed = density > 0f;
        int rain = GraphicsRules.PrecipAmount(RainAmount, density);
        int snow = GraphicsRules.PrecipAmount(SnowAmount, density);
        if (_rain.Amount != rain) _rain.Amount = rain;
        if (_snow.Amount != snow) _snow.Amount = snow;
    }

    private bool Changed(Slot slot, Vector4 packed, float epsilon) => _gate.Offer((int)slot, packed, epsilon);

    private bool Changed(Slot slot, float value) => Changed(slot, new Vector4(value, 0f, 0f, 0f), ColorEpsilon);

    private bool Changed(Slot slot, Color value) =>
        Changed(slot, new Vector4(value.R, value.G, value.B, value.A), ColorEpsilon);

    private void Push(Slot slot, Vector4 packed, Variant value, float epsilon)
    {
        if (Changed(slot, packed, epsilon)) _skyMat.SetShaderParameter(Uniforms.Names[(int)slot], value);
    }

    private void Push(Slot slot, float value, float epsilon = ColorEpsilon) =>
        Push(slot, new Vector4(value, 0f, 0f, 0f), value, epsilon);

    private void Push(Slot slot, Vector3 value, float epsilon = DirectionEpsilon) =>
        Push(slot, new Vector4(value.X, value.Y, value.Z, 0f), value, epsilon);

    private void Push(Slot slot, Color value) =>
        Push(slot, new Vector4(value.R, value.G, value.B, value.A), value, ColorEpsilon);

    private void ApplyFog(float haze)
    {
        float reach = Terrain.Active?.FogEnd ?? RenderRange.FogEnd(RenderRange.Terrain(Config.ViewDistance));
        var fog = RenderRange.Fog(reach, haze);
        if (fog == _fog) return;
        _fog = fog;
        _env.FogDepthBegin = fog.Begin;
        _env.FogDepthEnd = fog.End;
        _env.FogDepthCurve = fog.Curve;
    }

    public void Tick(float dayFrac, Weather weather, Vector3 eye) => Tick(dayFrac, weather, eye, eye);

    public void Tick(float dayFrac, Weather weather, Vector3 followPos, Vector3 eye)
    {
        dayFrac = SkyCurves.Wrap(dayFrac);
        _lastWeather = weather;
        _followPos = followPos;
        double now = Time.GetTicksUsec() / UsPerSecond;
        Simulate(double.IsNaN(_lastTickAt) ? 0f : (float)(now - _lastTickAt));
        _lastTickAt = now;
        _gate.BeginFrame(now, urgent: _flash > SkyCurves.FlashVisible);

        float sunAlt = SkyCurves.SunAltitude(dayFrac);
        float az = SkyCurves.Azimuth(dayFrac);
        float moonAz = az + SkyCurves.MoonOppositionDeg;
        float moonAlt = SkyCurves.MoonAltitude(sunAlt);
        var sunRotation = SkyCurves.LightRotationDeg(sunAlt, az);
        if (Changed(Slot.SunRotation, new Vector4(sunRotation.X, sunRotation.Y, 0f, 0f), AngleEpsilonDeg))
        {
            _sun.RotationDegrees = sunRotation;
            _moon.RotationDegrees = SkyCurves.LightRotationDeg(-sunAlt, moonAz);
            _sunDir = SkyCurves.LightForward(sunRotation);
            _moonDir = SkyCurves.Direction(moonAz, moonAlt);
        }

        float day = SkyCurves.Day(sunAlt);
        float amb = SkyCurves.Ambient(sunAlt, NightAltitude);
        float gold = SkyCurves.Gold(sunAlt);
        _storm = weather == Weather.Rainy;
        float overcast = SkyCurves.Overcast(weather);
        gold *= 1f - SkyCurves.GoldOvercastDim * overcast;
        Color cloudTop = _storm ? StormTop : Overcast * SkyCurves.OvercastCloudTopShade;
        Color cloudHor = _storm ? StormHorizon : Overcast;

        Color top = NightTop.Lerp(DayTop, amb);
        Color hor = NightHorizon.Lerp(DayHorizon, amb).Lerp(GoldHorizon, gold);
        if (overcast > 0f)
        {
            float tintDay = overcast * amb;
            float tint = _storm ? Mathf.Max(tintDay, overcast * SkyCurves.StormTintFloor) : tintDay;
            top = top.Lerp(cloudTop, tint);
            hor = hor.Lerp(cloudHor, tint);
        }
        float skyEnergy = Mathf.Lerp(NightSkyEnergy, 1f, amb) * (_storm ? SkyCurves.StormSkyEnergy : 1f);
        float ambient = Mathf.Lerp(NightAmbient, 1f, amb)
                        * (1f - (_storm ? SkyCurves.StormAmbientDim : SkyCurves.OvercastAmbientDim) * overcast);
        if (_flash > SkyCurves.FlashVisible)
        {
            skyEnergy += _flash * SkyCurves.FlashSkyEnergy;
            ambient += _flash * SkyCurves.FlashAmbient;
        }

        var sunLight = SunGoldColor.Lerp(SunDayColor, day);
        float cloudSun = ApplyClouds(day, amb, overcast, sunLight, hor, eye);

        SetShown(_sun, ref _sunShown, sunAlt > SkyCurves.SunHiddenBelowDeg);
        var sunColor = sunLight.Lerp(SkyCurves.SunBlockColor, _sunBlock * SkyCurves.SunBlockTint);
        if (Changed(Slot.SunColor, sunColor)) _sun.LightColor = sunColor;
        float sunEnergy = Mathf.Lerp(0f, SkyCurves.SunDayEnergy, day)
                          * (1f - (_storm ? SkyCurves.StormSunDim : SkyCurves.OvercastSunDim) * overcast) * cloudSun;
        if (Changed(Slot.SunEnergy, sunEnergy)) _sun.LightEnergy = sunEnergy;
        // NOT _sunBlock: a penumbra that breathes with cloud cover is what made tree shadows crawl.
        float angular = _pcss ? Mathf.Lerp(SunAngularClear, SunAngularOvercast, overcast) : 0f;
        if (Changed(Slot.SunAngular, angular)) _sun.LightAngularDistance = angular;
        SunShine = day * (1f - SkyCurves.OvercastShineDim * overcast) * cloudSun;

        float moonRise = Mathf.Clamp(moonAlt / SkyCurves.MoonRiseBandDeg, 0f, 1f);
        float moonWarm = Mathf.Clamp(moonAlt / SkyCurves.MoonPeakElevationDeg, 0f, 1f);
        _moonLit = moonRise * (1f - day);
        SetShown(_moon, ref _moonShown, _moonLit > SkyCurves.MoonVisibleAbove);
        var moonColor = MoonLightLow.Lerp(MoonLightHigh, moonWarm);
        if (Changed(Slot.MoonColor, moonColor)) _moon.LightColor = moonColor;
        float moonEnergy = _moonLit * NightMoonEnergy
                           * (1f - (_storm ? SkyCurves.StormMoonDim : SkyCurves.OvercastMoonDim) * overcast)
                           * (1f - MoonCloudBlock * _moonBlock);
        if (Changed(Slot.MoonEnergy, moonEnergy)) _moon.LightEnergy = moonEnergy;
        Push(Slot.MoonDir, _moonDir);
        Push(Slot.MoonDisc, _moonLit * (1f - MoonOvercastHaze * overcast));
        Push(Slot.MoonTint, MoonDiscLow.Lerp(MoonDiscHigh, moonWarm));

        Push(Slot.SkyTop, top);
        Push(Slot.SkyHorizon, hor);
        Push(Slot.SkyEnergy, skyEnergy);
        Push(Slot.SunTint, sunLight);
        Push(Slot.SunDisc, day * (1f - SkyCurves.OvercastSunDiscDim * overcast));
        Push(Slot.Stars,
            SkyCurves.Stars(sunAlt, NightAltitude) * (1f - SkyCurves.OvercastStarDim * overcast) * (1f - _flash));

        if (Changed(Slot.AmbientEnergy, ambient)) _env.AmbientLightEnergy = ambient;
        float fogDensity = VolFogDensity
                           + overcast * (_storm ? SkyCurves.StormFogDensity : SkyCurves.OvercastFogDensity);
        if (Changed(Slot.FogDensity, fogDensity)) _env.VolumetricFogDensity = fogDensity;
        ApplyFog(_storm ? SkyCurves.StormHaze : overcast);
        if (Changed(Slot.FogLight, hor)) _env.FogLightColor = hor;
        var fogAlbedo = SkyCurves.NightFogAlbedo.Lerp(SkyCurves.DayFogAlbedo, amb);
        if (Changed(Slot.FogAlbedo, fogAlbedo)) _env.VolumetricFogAlbedo = fogAlbedo;

        bool rain = weather == Weather.Rainy, snow = weather == Weather.Snow;
        SetEmitting(_rain, ref _rainOn, rain && _precipAllowed);
        SetEmitting(_snow, ref _snowOn, snow && _precipAllowed);
        _wetTarget = rain ? 1f : 0f;
        if (rain || snow)
        {
            var p = followPos;
            p.Y += SkyCurves.PrecipHeight;
            _rain.GlobalPosition = p;
            _snow.GlobalPosition = p;
        }
        if (rain)
        {
            var wd = WindDir;
            var wind = new Vector3(wd.X, 0f, wd.Y) * SkyCurves.Gust(_t);
            var fall = (Vector3.Down + wind).Normalized();
            if (Changed(Slot.RainFall, new Vector4(fall.X, fall.Y, fall.Z, 0f), DirectionEpsilon))
            {
                _rain.Quaternion = new Quaternion(Vector3.Down, fall);
                _rainMotion.Gravity = fall * SkyCurves.RainGravity;
            }
        }
    }

    private static void SetShown(Node3D light, ref bool shown, bool want)
    {
        if (shown == want) return;
        shown = want;
        light.Visible = want;
    }

    private static void SetEmitting(GpuParticles3D particles, ref bool on, bool want)
    {
        if (on == want) return;
        on = want;
        particles.Emitting = want;
    }

    private static GpuParticles3D BuildPrecip(bool rain)
    {
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(26f, 0.5f, 26f),
            Direction = new Vector3(0, -1, 0),
            Spread = 0f,
            Gravity = new Vector3(0, rain ? -60f : -3f, 0),
            InitialVelocityMin = rain ? 22f : 1.5f,
            InitialVelocityMax = rain ? 30f : 3.0f,
            ScaleMin = rain ? 1.0f : 0.6f,
            ScaleMax = rain ? 1.4f : 1.2f,
        };
        if (!rain)
        {
            pm.TurbulenceEnabled = true;
            pm.TurbulenceNoiseStrength = 1.2f;
            pm.TurbulenceNoiseScale = 1.0f;
        }

        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = rain ? BaseMaterial3D.BillboardModeEnum.FixedY : BaseMaterial3D.BillboardModeEnum.Enabled,
            AlbedoColor = rain ? new Color(0.66f, 0.73f, 0.84f, 0.42f) : new Color(1f, 1f, 1f, 0.85f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        if (rain) mat.AlbedoTexture = RainStreakTexture();
        var mesh = new QuadMesh
        {
            Size = rain ? new Vector2(0.045f, 1.15f) : new Vector2(0.12f, 0.12f),
            Material = mat,
        };

        return new GpuParticles3D
        {
            Amount = rain ? RainAmount : SnowAmount,
            Lifetime = rain ? 1.1 : 6.0,
            Emitting = false,
            ProcessMaterial = pm,
            DrawPass1 = mesh,
            LocalCoords = false,
            VisibilityAabb = new Aabb(new Vector3(-30, -30, -30), new Vector3(60, 60, 60)),
        };
    }

    private static ImageTexture? _rainStreak;
    private static ImageTexture RainStreakTexture()
    {
        if (_rainStreak != null) return _rainStreak;
        const int w = 8, h = 64;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (int y = 0; y < h; y++)
        {
            float along = Mathf.Pow(Mathf.Sin((float)y / (h - 1) * Mathf.Pi), 0.6f);
            for (int x = 0; x < w; x++)
            {
                float across = Mathf.Sin((float)x / (w - 1) * Mathf.Pi);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, along * across));
            }
        }
        _rainStreak = ImageTexture.CreateFromImage(img);
        return _rainStreak;
    }
}
