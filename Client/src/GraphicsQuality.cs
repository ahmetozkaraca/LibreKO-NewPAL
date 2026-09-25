using System;
using Godot;

namespace LibreKO;

public enum ShadowQuality { Off, Low, Medium, High, Ultra }

public enum GraphicsPreset { Low, Medium, High, Ultra, Custom }

public enum AdapterKind { Other, Integrated, Discrete, Virtual, Cpu }

public enum AoQuality { Off, Low, Medium, High }

public enum FogQuality { Off, Low, High }

public enum TextureQuality { Low, Medium, High }

public enum PerfOverlayMode { Off, Fps, Full }

public readonly record struct GraphicsOptions
{
    public float RenderScale { get; init; }
    public Config.UpscaleMode Upscale { get; init; }
    public Config.AaMode AntiAlias { get; init; }
    public bool DynamicResolution { get; init; }
    public float ViewDistance { get; init; }
    public float ObjectDetail { get; init; }
    public float TerrainDetail { get; init; }
    public ShadowQuality Shadows { get; init; }
    public float ShadowDistance { get; init; }
    public TextureQuality Textures { get; init; }
    public Viewport.AnisotropicFiltering Anisotropy { get; init; }
    public AoQuality AmbientOcclusion { get; init; }
    public FogQuality VolumetricFog { get; init; }
    public bool Clouds { get; init; }
    public bool WaterRefraction { get; init; }
    public float WeatherDensity { get; init; }
    public bool Bloom { get; init; }
    public int FxDistance { get; init; }
    public CrowdOptions Crowd { get; init; }
}

public readonly record struct ShadowTier(
    int Splits,
    float MaxDistance,
    int AtlasSize,
    RenderingServer.ShadowQuality Filter,
    float Blur,
    bool Pcss);

public readonly record struct AoTier(
    RenderingServer.EnvironmentSsaoQuality Quality,
    bool HalfSize,
    int BlurPasses);

public readonly record struct FogTier(int VolumeSize, int VolumeDepth, bool Filter);

public static class GraphicsPresets
{
    private static readonly GraphicsPreset[] Selectable =
        { GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High, GraphicsPreset.Ultra };

    private const int FractionDigits = 2;

    private static readonly GraphicsOptions LowOptions = new()
    {
        RenderScale = 0.77f, Upscale = Config.UpscaleMode.Fsr1, AntiAlias = Config.AaMode.Fxaa,
        DynamicResolution = true, ViewDistance = 0.5f, ObjectDetail = 0.6f, TerrainDetail = 0.6f,
        Shadows = ShadowQuality.Low, ShadowDistance = Shadows(ShadowQuality.Low).MaxDistance, Textures = TextureQuality.Medium,
        Anisotropy = Viewport.AnisotropicFiltering.Anisotropy2X, AmbientOcclusion = AoQuality.Off,
        VolumetricFog = FogQuality.Off, Clouds = false, WaterRefraction = false, WeatherDensity = 0.4f,
        Bloom = false, FxDistance = 100,
        Crowd = new CrowdOptions(150, 15, 100f, ShadowCasters.Off, FxQuality.Full, FxQuality.Reduced,
            FxQuality.Minimal, FxQuality.Reduced, 0.5f, CrowdSettings.DefaultNameplateDistance,
            true, true, true, true, 0),
    };

    private static readonly GraphicsOptions MediumOptions = LowOptions with
    {
        RenderScale = 1f, Upscale = Config.UpscaleMode.Off, AntiAlias = Config.AaMode.Smaa,
        ViewDistance = 0.75f, ObjectDetail = 0.8f, TerrainDetail = 0.8f,
        Shadows = ShadowQuality.Medium, ShadowDistance = Shadows(ShadowQuality.Medium).MaxDistance, Textures = TextureQuality.High,
        Anisotropy = Viewport.AnisotropicFiltering.Anisotropy4X, Clouds = true, WaterRefraction = true,
        WeatherDensity = 0.7f, Bloom = true, FxDistance = 140,
        Crowd = LowOptions.Crowd with
        {
            MaxVisiblePlayers = 300, DetailedCharacters = 25, CharacterDistance = 130f,
            CharacterShadows = ShadowCasters.Self, PartyFx = FxQuality.Full, AllyFx = FxQuality.Reduced,
            EnemyFx = FxQuality.Full, ParticleDensity = 0.75f,
        },
    };

    private static readonly GraphicsOptions HighOptions = MediumOptions with
    {
        AntiAlias = Config.AaMode.Msaa2X, DynamicResolution = false, ViewDistance = 1f, ObjectDetail = 1f,
        TerrainDetail = 1f, Shadows = ShadowQuality.High, ShadowDistance = Shadows(ShadowQuality.High).MaxDistance,
        Anisotropy = Viewport.AnisotropicFiltering.Anisotropy8X, AmbientOcclusion = AoQuality.Medium,
        WeatherDensity = 1f, FxDistance = 180,
        Crowd = MediumOptions.Crowd with
        {
            MaxVisiblePlayers = 600, DetailedCharacters = 40, CharacterDistance = 160f,
            CharacterShadows = ShadowCasters.Party, AllyFx = FxQuality.Full, ParticleDensity = 1f,
            SimulatedCapes = 5,
        },
    };

    private static readonly GraphicsOptions UltraOptions = HighOptions with
    {
        AntiAlias = Config.AaMode.Msaa4X, ObjectDetail = 1.25f, TerrainDetail = 1.25f,
        Shadows = ShadowQuality.Ultra, ShadowDistance = Shadows(ShadowQuality.Ultra).MaxDistance,
        Anisotropy = Viewport.AnisotropicFiltering.Anisotropy16X, AmbientOcclusion = AoQuality.High,
        FxDistance = 250,
        Crowd = HighOptions.Crowd with
        {
            MaxVisiblePlayers = 1000, DetailedCharacters = 60, CharacterDistance = 220f,
            CharacterShadows = ShadowCasters.All, SimulatedCapes = 15,
        },
    };

    public static GraphicsOptions For(GraphicsPreset preset) => preset switch
    {
        GraphicsPreset.Low => LowOptions,
        GraphicsPreset.Medium => MediumOptions,
        GraphicsPreset.Ultra => UltraOptions,
        _ => HighOptions,
    };

    public static GraphicsOptions Apply(GraphicsPreset preset, GraphicsOptions current)
    {
        var table = For(preset);
        return table with { Crowd = KeepPersonal(table.Crowd, current.Crowd) };
    }

    public static GraphicsPreset Match(GraphicsOptions options)
    {
        var normalized = Normalize(options);
        foreach (var preset in Selectable)
        {
            var table = For(preset);
            if (Normalize(table) == normalized with { Crowd = KeepPersonal(normalized.Crowd, table.Crowd) })
                return preset;
        }
        return GraphicsPreset.Custom;
    }

    private static CrowdOptions KeepPersonal(CrowdOptions table, CrowdOptions personal) => table with
    {
        NameplateDistance = personal.NameplateDistance,
        ShowOwnName = personal.ShowOwnName,
        ShowPlayerNames = personal.ShowPlayerNames,
        ShowNpcNames = personal.ShowNpcNames,
        ShowMonsterNames = personal.ShowMonsterNames,
    };

    private static GraphicsOptions Normalize(GraphicsOptions o)
    {
        var sane = GraphicsRules.Sanitize(o);
        return sane with
        {
            RenderScale = Fraction(sane.RenderScale),
            ViewDistance = Fraction(sane.ViewDistance),
            ObjectDetail = Fraction(sane.ObjectDetail),
            TerrainDetail = Fraction(sane.TerrainDetail),
            ShadowDistance = MathF.Round(sane.ShadowDistance),
            WeatherDensity = Fraction(sane.WeatherDensity),
            Crowd = sane.Crowd with
            {
                CharacterDistance = MathF.Round(sane.Crowd.CharacterDistance),
                ParticleDensity = Fraction(sane.Crowd.ParticleDensity),
                NameplateDistance = MathF.Round(sane.Crowd.NameplateDistance),
            },
        };
    }

    private static float Fraction(float value) => MathF.Round(value, FractionDigits);

    public static ShadowTier Shadows(ShadowQuality quality) => quality switch
    {
        ShadowQuality.Low => new ShadowTier(1, 50f, 1024, RenderingServer.ShadowQuality.SoftVeryLow, 1f, false),
        ShadowQuality.Medium => new ShadowTier(2, 80f, 2048, RenderingServer.ShadowQuality.SoftLow, 1.5f, false),
        ShadowQuality.High => new ShadowTier(4, 100f, 4096, RenderingServer.ShadowQuality.SoftLow, 1.5f, false),
        ShadowQuality.Ultra => new ShadowTier(4, 150f, 4096, RenderingServer.ShadowQuality.SoftMedium, 1.5f, true),
        _ => new ShadowTier(1, 50f, 1024, RenderingServer.ShadowQuality.Hard, 0f, false),
    };

    public static AoTier AmbientOcclusion(AoQuality quality) => quality switch
    {
        AoQuality.Low => new AoTier(RenderingServer.EnvironmentSsaoQuality.VeryLow, true, 1),
        AoQuality.High => new AoTier(RenderingServer.EnvironmentSsaoQuality.High, false, 3),
        _ => new AoTier(RenderingServer.EnvironmentSsaoQuality.Medium, true, 2),
    };

    public static FogTier Fog(FogQuality quality) => quality == FogQuality.High
        ? new FogTier(128, 128, true)
        : new FogTier(64, 64, false);
}

public static class GraphicsRules
{
    public const float SupersampleThreshold = 1f;
    public const float MipBiasLow = 1f;
    public const float MipBiasMedium = 0.5f;
    public const float MeshLodThresholdPixels = 1f;
    public const float MaxMeshLodThresholdPixels = 4f;

    public static GraphicsOptions Sanitize(GraphicsOptions o)
    {
        float scale = Math.Clamp(o.RenderScale, Config.RenderScaleMin, Config.RenderScaleMax);
        var upscale = UpscaleAllowed(o.Upscale, scale) ? o.Upscale : Config.UpscaleMode.Off;
        var aa = AaAllowed(o.AntiAlias, upscale) ? o.AntiAlias : Config.AaMode.Off;
        return o with
        {
            RenderScale = scale,
            Upscale = upscale,
            AntiAlias = aa,
            ViewDistance = Math.Clamp(o.ViewDistance, Config.ViewDistanceMin, Config.ViewDistanceMax),
            ObjectDetail = Math.Clamp(o.ObjectDetail, Config.DetailMin, Config.DetailMax),
            TerrainDetail = Math.Clamp(o.TerrainDetail, Config.DetailMin, Config.DetailMax),
            ShadowDistance = Math.Clamp(o.ShadowDistance, Config.ShadowDistanceMin, Config.ShadowDistanceMax),
            Anisotropy = Enum.IsDefined(o.Anisotropy) && o.Anisotropy != Viewport.AnisotropicFiltering.Max
                ? o.Anisotropy
                : Viewport.AnisotropicFiltering.Anisotropy4X,
            WeatherDensity = Math.Clamp(o.WeatherDensity, 0f, 1f),
            FxDistance = Math.Clamp(o.FxDistance, Config.FxDistanceMin, Config.FxDistanceMax),
            Crowd = CrowdSettings.Clamp(o.Crowd),
        };
    }

    public static bool UpscaleAllowed(Config.UpscaleMode upscale, float renderScale) =>
        upscale == Config.UpscaleMode.Off || renderScale <= SupersampleThreshold;

    public static bool AaAvailable(Config.AaMode aa, bool forwardPlus) => forwardPlus || aa != Config.AaMode.Taa;

    public static bool AaAllowed(Config.AaMode aa, Config.UpscaleMode upscale) =>
        upscale != Config.UpscaleMode.Fsr2 || aa == Config.AaMode.Off;

    public static bool Temporal(GraphicsOptions o) =>
        o.Upscale == Config.UpscaleMode.Fsr2 || o.AntiAlias == Config.AaMode.Taa;

    public static float EffectiveScale(GraphicsOptions o, bool supported) =>
        supported ? Math.Clamp(o.RenderScale, Config.RenderScaleMin, Config.RenderScaleMax) : 1f;

    public static Viewport.Scaling3DModeEnum ScalingMode(GraphicsOptions o, bool supported)
    {
        if (!supported || o.RenderScale > SupersampleThreshold) return Viewport.Scaling3DModeEnum.Bilinear;
        return o.Upscale switch
        {
            Config.UpscaleMode.Fsr1 => Viewport.Scaling3DModeEnum.Fsr,
            Config.UpscaleMode.Fsr2 => Viewport.Scaling3DModeEnum.Fsr2,
            _ when o.DynamicResolution => Viewport.Scaling3DModeEnum.Fsr,
            _ => Viewport.Scaling3DModeEnum.Bilinear,
        };
    }

    public static Viewport.Msaa Msaa(Config.AaMode aa) => aa switch
    {
        Config.AaMode.Msaa2X => Viewport.Msaa.Msaa2X,
        Config.AaMode.Msaa4X => Viewport.Msaa.Msaa4X,
        _ => Viewport.Msaa.Disabled,
    };

    public static Viewport.ScreenSpaceAAEnum ScreenSpaceAa(Config.AaMode aa) => aa switch
    {
        Config.AaMode.Fxaa => Viewport.ScreenSpaceAAEnum.Fxaa,
        Config.AaMode.Smaa => Viewport.ScreenSpaceAAEnum.Smaa,
        _ => Viewport.ScreenSpaceAAEnum.Disabled,
    };

    public static float MipBias(TextureQuality quality) => quality switch
    {
        TextureQuality.Low => MipBiasLow,
        TextureQuality.Medium => MipBiasMedium,
        _ => 0f,
    };

    public static Godot.Sky.RadianceSizeEnum Radiance(TextureQuality quality) => quality switch
    {
        TextureQuality.Low => Godot.Sky.RadianceSizeEnum.Size32,
        TextureQuality.Medium => Godot.Sky.RadianceSizeEnum.Size64,
        _ => Godot.Sky.RadianceSizeEnum.Size128,
    };

    public static int PrecipAmount(int full, float density) =>
        Math.Max(1, (int)MathF.Round(full * Math.Clamp(density, 0f, 1f)));

    public static float MeshLodThreshold(float objectDetail) =>
        Math.Min(MaxMeshLodThresholdPixels, MeshLodThresholdPixels / Math.Max(Config.DetailMin, objectDetail));
}

public static class SettingsMigration
{
    public const int LegacyCapesOn = 10;

    public static FxQuality FxFromOthers(Config.OthersFxLevel level) => level switch
    {
        Config.OthersFxLevel.Reduced => FxQuality.Reduced,
        Config.OthersFxLevel.Off => FxQuality.Off,
        _ => FxQuality.Full,
    };

    public static AoQuality AoFromToggle(bool on) => on ? AoQuality.Medium : AoQuality.Off;

    public static FogQuality FogFromToggle(bool on) => on ? FogQuality.Low : FogQuality.Off;

    public static int CapesFromToggle(bool on) => on ? LegacyCapesOn : 0;

    public static Config.SyncMode SyncFromToggle(bool on) => on ? Config.SyncMode.On : Config.SyncMode.Off;

    public static float ScaleFromUpscale(Config.UpscaleMode upscale, Config.UpscaleLevel level) =>
        upscale == Config.UpscaleMode.Off ? 1f : MathF.Round(Config.ScaleFor(level), 2);

    public static GraphicsOptions LegacyBase(ShadowQuality oldShadows, GraphicsOptions current)
    {
        var preset = oldShadows switch
        {
            ShadowQuality.Off or ShadowQuality.Low => GraphicsPreset.Low,
            ShadowQuality.Medium => GraphicsPreset.Medium,
            ShadowQuality.Ultra => GraphicsPreset.Ultra,
            _ => GraphicsPreset.High,
        };
        return GraphicsPresets.Apply(preset, current) with
        {
            Shadows = oldShadows,
            ShadowDistance = GraphicsPresets.Shadows(oldShadows).MaxDistance,
        };
    }
}

public static class GraphicsAutoDetect
{
    private const long LowMemoryBytes = 8L * 1024 * 1024 * 1024;

    public const double ProbeHighMs = 15.0;
    public const double ProbeMediumMs = 45.0;

    private static readonly string[] EntryDiscrete =
    {
        " MX", "GT 7", "GT 10", "GTX 6", "GTX 7", "GTX 9", "GTX 1050",
        "RX 460", "RX 550", "RX 560", "RX 6400", "RX 6500",
    };

    private static readonly string[] CapableIntegrated = { "Apple M", "780M", "880M", "890M", "Arc" };

    public static GraphicsPreset Pick(AdapterKind kind, string adapterName, long physicalMemoryBytes, bool forwardPlus)
    {
        if (!forwardPlus) return GraphicsPreset.Low;
        bool lowMemory = physicalMemoryBytes > 0 && physicalMemoryBytes < LowMemoryBytes;
        return kind switch
        {
            AdapterKind.Discrete => lowMemory || Mentions(adapterName, EntryDiscrete)
                ? GraphicsPreset.Medium
                : GraphicsPreset.High,
            AdapterKind.Integrated => !lowMemory && Mentions(adapterName, CapableIntegrated)
                ? GraphicsPreset.Medium
                : GraphicsPreset.Low,
            _ => GraphicsPreset.Low,
        };
    }

    public static GraphicsPreset Refine(GraphicsPreset adapterPick, double probeGpuMs)
    {
        if (probeGpuMs <= 0 || adapterPick == GraphicsPreset.Custom) return adapterPick;
        var measured = probeGpuMs <= ProbeHighMs ? GraphicsPreset.High
            : probeGpuMs <= ProbeMediumMs ? GraphicsPreset.Medium
            : GraphicsPreset.Low;
        int lowest = Math.Max((int)GraphicsPreset.Low, (int)adapterPick - 1);
        int highest = Math.Min((int)GraphicsPreset.High, (int)adapterPick + 1);
        return (GraphicsPreset)Math.Clamp((int)measured, lowest, highest);
    }

    private static bool Mentions(string name, string[] markers)
    {
        foreach (var marker in markers)
            if (name.Contains(marker, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

public static class PerfOverlays
{
    public static PerfOverlayMode Next(PerfOverlayMode mode) => mode switch
    {
        PerfOverlayMode.Off => PerfOverlayMode.Fps,
        PerfOverlayMode.Fps => PerfOverlayMode.Full,
        _ => PerfOverlayMode.Off,
    };
}

public sealed class OverrideSnapshot<T> where T : struct
{
    private T _saved;

    public bool Active { get; private set; }

    public void Begin(T current)
    {
        if (Active) return;
        _saved = current;
        Active = true;
    }

    public T Persisted(T live) => Active ? _saved : live;

    public T End()
    {
        Active = false;
        return _saved;
    }

    public void Release() => Active = false;
}

public static class DisplayModes
{
    public static int ChosenMonitor(int saved, int shown, int selected) => selected == shown ? saved : selected;

    private static readonly Vector2I[] Common =
    {
        new(3840, 2160), new(3440, 1440), new(2560, 1600), new(2560, 1440), new(2560, 1080), new(1920, 1200),
        new(1920, 1080), new(1680, 1050), new(1600, 900), new(1440, 900), new(1366, 768), new(1280, 800),
        new(1280, 720),
    };

    public static Vector2I[] For(Vector2I native, Vector2I current)
    {
        var sizes = new System.Collections.Generic.List<Vector2I> { native };
        foreach (var size in Common)
            if (size.X <= native.X && size.Y <= native.Y && size != native) sizes.Add(size);
        bool fits = current.X >= Config.MinWindowWidth && current.Y >= Config.MinWindowHeight
            && current.X <= native.X && current.Y <= native.Y;
        if (fits && !sizes.Contains(current)) sizes.Add(current);
        return sizes.ToArray();
    }
}

public sealed class RevertCountdown(double seconds)
{
    public const double DefaultSeconds = 15;

    private double _left;

    public bool Active { get; private set; }

    public int SecondsLeft => (int)Math.Ceiling(Math.Max(0, _left));

    public static bool NeedsConfirmation(Config.VideoState before, Config.VideoState after) =>
        before.Mode != after.Mode || before.Monitor != after.Monitor
        || (after.Mode == Config.VideoMode.Windowed && (before.Width != after.Width || before.Height != after.Height));

    public void Start()
    {
        _left = seconds;
        Active = true;
    }

    public void Cancel() => Active = false;

    public bool Tick(double delta)
    {
        if (!Active) return false;
        _left -= delta;
        if (_left > 0) return false;
        Active = false;
        return true;
    }
}
