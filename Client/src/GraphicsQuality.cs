using System;
using Godot;

namespace LibreKO;

public enum ShadowQuality { Off, Low, Medium, High, Ultra }

public enum GraphicsPreset { Low, Medium, High, Ultra, Custom }

public enum AdapterKind { Other, Integrated, Discrete, Virtual, Cpu }

public readonly record struct GraphicsOptions(
    ShadowQuality Shadows,
    bool Ssao,
    bool VolumetricFog,
    bool Bloom,
    bool Clouds,
    bool Capes,
    bool WaterRefraction,
    bool DynamicResolution,
    Config.AaMode AntiAlias,
    Config.UpscaleMode Upscale,
    Config.UpscaleLevel UpscaleQuality,
    float ViewDistance,
    int FxDistance,
    Config.OthersFxLevel OthersFx);

public readonly record struct ShadowTier(
    int Splits,
    float MaxDistance,
    int AtlasSize,
    RenderingServer.ShadowQuality Filter,
    float Blur,
    bool Pcss);

public static class GraphicsPresets
{
    private static readonly GraphicsPreset[] Selectable =
        { GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High, GraphicsPreset.Ultra };

    private const float ViewDistanceTolerance = 0.01f;
    private const Config.UpscaleLevel IdleUpscaleQuality = Config.UpscaleLevel.Quality;

    private static readonly GraphicsOptions LowOptions = new(
        ShadowQuality.Low, Ssao: false, VolumetricFog: false, Bloom: false, Clouds: false, Capes: false,
        WaterRefraction: false, DynamicResolution: true, Config.AaMode.Fxaa, Config.UpscaleMode.Fsr1,
        Config.UpscaleLevel.UltraQuality, ViewDistance: 0.5f, FxDistance: 100, Config.OthersFxLevel.Reduced);

    private static readonly GraphicsOptions MediumOptions = new(
        ShadowQuality.Medium, Ssao: false, VolumetricFog: false, Bloom: true, Clouds: true, Capes: false,
        WaterRefraction: true, DynamicResolution: true, Config.AaMode.Fxaa, Config.UpscaleMode.Off,
        IdleUpscaleQuality, ViewDistance: 0.75f, FxDistance: 140, Config.OthersFxLevel.Full);

    private static readonly GraphicsOptions HighOptions = new(
        ShadowQuality.High, Ssao: true, VolumetricFog: false, Bloom: true, Clouds: true, Capes: false,
        WaterRefraction: true, DynamicResolution: false, Config.AaMode.Msaa2X, Config.UpscaleMode.Off,
        IdleUpscaleQuality, ViewDistance: 1f, FxDistance: 180, Config.OthersFxLevel.Full);

    private static readonly GraphicsOptions UltraOptions = new(
        ShadowQuality.Ultra, Ssao: true, VolumetricFog: false, Bloom: true, Clouds: true, Capes: true,
        WaterRefraction: true, DynamicResolution: false, Config.AaMode.Msaa4X, Config.UpscaleMode.Off,
        IdleUpscaleQuality, ViewDistance: 1f, FxDistance: 250, Config.OthersFxLevel.Full);

    public static GraphicsOptions For(GraphicsPreset preset) => preset switch
    {
        GraphicsPreset.Low => LowOptions,
        GraphicsPreset.Medium => MediumOptions,
        GraphicsPreset.Ultra => UltraOptions,
        _ => HighOptions,
    };

    public static GraphicsPreset Match(GraphicsOptions options)
    {
        var normalized = Normalize(options);
        foreach (var preset in Selectable)
        {
            var table = For(preset);
            if (Math.Abs(table.ViewDistance - normalized.ViewDistance) <= ViewDistanceTolerance
                && table == normalized with { ViewDistance = table.ViewDistance })
                return preset;
        }
        return GraphicsPreset.Custom;
    }

    private static GraphicsOptions Normalize(GraphicsOptions options) =>
        options.Upscale == Config.UpscaleMode.Off ? options with { UpscaleQuality = IdleUpscaleQuality } : options;

    public static ShadowTier Shadows(ShadowQuality quality) => quality switch
    {
        ShadowQuality.Low => new ShadowTier(1, 50f, 1024, RenderingServer.ShadowQuality.SoftVeryLow, 1f, false),
        ShadowQuality.Medium => new ShadowTier(2, 100f, 2048, RenderingServer.ShadowQuality.SoftLow, 1.5f, false),
        ShadowQuality.Ultra => new ShadowTier(4, 100f, 4096, RenderingServer.ShadowQuality.SoftMedium, 1.5f, true),
        _ => new ShadowTier(2, 100f, 2048, RenderingServer.ShadowQuality.SoftLow, 1.5f, false),
    };
}

public static class GraphicsAutoDetect
{
    private const long LowMemoryBytes = 8L * 1024 * 1024 * 1024;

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

    private static bool Mentions(string name, string[] markers)
    {
        foreach (var marker in markers)
            if (name.Contains(marker, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
