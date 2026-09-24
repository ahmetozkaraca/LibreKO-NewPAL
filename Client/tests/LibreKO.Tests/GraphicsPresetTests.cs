using Godot;
using Xunit;

namespace LibreKO.Tests;

public class GraphicsPresetTests
{
    public static TheoryData<GraphicsPreset> Presets => new()
    {
        GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High, GraphicsPreset.Ultra,
    };

    [Theory]
    [MemberData(nameof(Presets))]
    public void EveryPresetIsRecognisedFromItsOwnOptions(GraphicsPreset preset)
    {
        Assert.Equal(preset, GraphicsPresets.Match(GraphicsPresets.For(preset)));
    }

    [Fact]
    public void LowTurnsOffTheExpensiveEffectsAndUpscales()
    {
        var low = GraphicsPresets.For(GraphicsPreset.Low);

        Assert.False(low.Ssao);
        Assert.False(low.Bloom);
        Assert.False(low.Clouds);
        Assert.Equal(Config.AaMode.Fxaa, low.AntiAlias);
        Assert.Equal(Config.UpscaleMode.Fsr1, low.Upscale);
        Assert.Equal(Config.UpscaleLevel.UltraQuality, low.UpscaleQuality);
        Assert.Equal(0.5f, low.ViewDistance);
        Assert.Equal(100, low.FxDistance);
        Assert.Equal(Config.OthersFxLevel.Reduced, low.OthersFx);
        Assert.Equal(1, GraphicsPresets.Shadows(low.Shadows).Splits);
        Assert.False(GraphicsPresets.Shadows(low.Shadows).Pcss);
    }

    [Fact]
    public void HighKeepsTodaysDefaultsWithoutSoftShadows()
    {
        var high = GraphicsPresets.For(GraphicsPreset.High);

        Assert.True(high.Ssao);
        Assert.True(high.Bloom);
        Assert.True(high.Clouds);
        Assert.Equal(Config.AaMode.Msaa2X, high.AntiAlias);
        Assert.Equal(1f, high.ViewDistance);
        Assert.False(GraphicsPresets.Shadows(high.Shadows).Pcss);
    }

    [Fact]
    public void OnlyUltraShadowsUseSoftPenumbras()
    {
        Assert.True(GraphicsPresets.Shadows(ShadowQuality.Ultra).Pcss);
        Assert.False(GraphicsPresets.Shadows(ShadowQuality.High).Pcss);
        Assert.False(GraphicsPresets.Shadows(ShadowQuality.Medium).Pcss);
        Assert.False(GraphicsPresets.Shadows(ShadowQuality.Low).Pcss);
    }

    [Fact]
    public void ChangingAnyOptionMakesTheSelectionCustom()
    {
        var edited = GraphicsPresets.For(GraphicsPreset.High) with { Bloom = false };

        Assert.Equal(GraphicsPreset.Custom, GraphicsPresets.Match(edited));
    }

    [Fact]
    public void ChangingTheOthersEffectsLevelMakesTheSelectionCustom()
    {
        var edited = GraphicsPresets.For(GraphicsPreset.Medium) with { OthersFx = Config.OthersFxLevel.Off };

        Assert.Equal(GraphicsPreset.Custom, GraphicsPresets.Match(edited));
    }

    [Fact]
    public void SliderRoundingStillMatchesThePreset()
    {
        var nudged = GraphicsPresets.For(GraphicsPreset.Medium) with { ViewDistance = 0.7500001f };

        Assert.Equal(GraphicsPreset.Medium, GraphicsPresets.Match(nudged));
    }

    [Fact]
    public void UpscaleQualityIsIgnoredWhileUpscalingIsOff()
    {
        var high = GraphicsPresets.For(GraphicsPreset.High) with { UpscaleQuality = Config.UpscaleLevel.Performance };

        Assert.Equal(GraphicsPreset.High, GraphicsPresets.Match(high));
    }

    [Fact]
    public void ShadowTiersGrowWithQuality()
    {
        var low = GraphicsPresets.Shadows(ShadowQuality.Low);
        var high = GraphicsPresets.Shadows(ShadowQuality.High);
        var ultra = GraphicsPresets.Shadows(ShadowQuality.Ultra);

        Assert.True(low.MaxDistance < high.MaxDistance);
        Assert.True(low.AtlasSize < high.AtlasSize);
        Assert.True(high.AtlasSize < ultra.AtlasSize);
        Assert.True(low.Filter < high.Filter);
        Assert.Equal(RenderingServer.ShadowQuality.SoftLow, high.Filter);
    }

    [Fact]
    public void LowDrawsAtFullResolutionWhereTheRendererCannotUpscale()
    {
        var low = GraphicsPresets.For(GraphicsPreset.Low);

        Assert.Equal(1f, Config.RenderScaleFor(low.Upscale, low.UpscaleQuality, supported: false));
        Assert.Equal(Config.ScaleFor(low.UpscaleQuality), Config.RenderScaleFor(low.Upscale, low.UpscaleQuality, supported: true));
    }

    [Fact]
    public void UpscalingOffAlwaysDrawsAtFullResolution()
    {
        Assert.Equal(1f, Config.RenderScaleFor(Config.UpscaleMode.Off, Config.UpscaleLevel.Performance, supported: true));
    }

    private const long Gigabyte = 1024L * 1024 * 1024;

    [Theory]
    [InlineData(AdapterKind.Discrete, "NVIDIA GeForce RTX 3060", 16, GraphicsPreset.High)]
    [InlineData(AdapterKind.Discrete, "NVIDIA GeForce GTX 1050 Ti", 16, GraphicsPreset.Medium)]
    [InlineData(AdapterKind.Discrete, "NVIDIA GeForce GTX 1660 SUPER", 16, GraphicsPreset.High)]
    [InlineData(AdapterKind.Discrete, "NVIDIA GeForce MX450", 16, GraphicsPreset.Medium)]
    [InlineData(AdapterKind.Discrete, "AMD Radeon RX 6700 XT", 4, GraphicsPreset.Medium)]
    [InlineData(AdapterKind.Integrated, "Intel(R) UHD Graphics 620", 16, GraphicsPreset.Low)]
    [InlineData(AdapterKind.Integrated, "AMD Radeon 780M Graphics", 32, GraphicsPreset.Medium)]
    [InlineData(AdapterKind.Integrated, "AMD Radeon 780M Graphics", 4, GraphicsPreset.Low)]
    [InlineData(AdapterKind.Cpu, "llvmpipe", 16, GraphicsPreset.Low)]
    [InlineData(AdapterKind.Other, "", 0, GraphicsPreset.Low)]
    public void FirstRunPicksAPresetFromTheAdapter(AdapterKind kind, string name, int ramGb, GraphicsPreset expected)
    {
        Assert.Equal(expected, GraphicsAutoDetect.Pick(kind, name, ramGb * Gigabyte, forwardPlus: true));
    }

    [Fact]
    public void RenderersWithoutForwardPlusStartOnLow()
    {
        Assert.Equal(GraphicsPreset.Low,
            GraphicsAutoDetect.Pick(AdapterKind.Discrete, "NVIDIA GeForce RTX 4090", 64 * Gigabyte, forwardPlus: false));
    }

    [Fact]
    public void FirstRunNeverPicksUltra()
    {
        foreach (AdapterKind kind in System.Enum.GetValues<AdapterKind>())
            Assert.NotEqual(GraphicsPreset.Ultra,
                GraphicsAutoDetect.Pick(kind, "NVIDIA GeForce RTX 5090", 128 * Gigabyte, forwardPlus: true));
    }
}
