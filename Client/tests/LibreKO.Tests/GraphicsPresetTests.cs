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
    public void LowTurnsOffTheExpensiveEffectsAndUpscalesWithFsr1()
    {
        var low = GraphicsPresets.For(GraphicsPreset.Low);

        Assert.Equal(AoQuality.Off, low.AmbientOcclusion);
        Assert.False(low.Bloom);
        Assert.False(low.Clouds);
        Assert.Equal(Config.AaMode.Fxaa, low.AntiAlias);
        Assert.Equal(Config.UpscaleMode.Fsr1, low.Upscale);
        Assert.True(low.RenderScale < 1f);
        Assert.Equal(0.5f, low.ViewDistance);
        Assert.Equal(100, low.FxDistance);
        Assert.Equal(1, GraphicsPresets.Shadows(low.Shadows).Splits);
        Assert.False(GraphicsPresets.Shadows(low.Shadows).Pcss);
    }

    [Fact]
    public void LowKeepsTheCrowdSmallAndOthersEffectsReduced()
    {
        var crowd = GraphicsPresets.For(GraphicsPreset.Low).Crowd;

        Assert.Equal(150, crowd.MaxVisiblePlayers);
        Assert.Equal(15, crowd.DetailedCharacters);
        Assert.Equal(FxQuality.Full, crowd.SelfFx);
        Assert.NotEqual(FxQuality.Full, crowd.AllyFx);
        Assert.NotEqual(FxQuality.Full, crowd.EnemyFx);
        Assert.Equal(ShadowCasters.Off, crowd.CharacterShadows);
        Assert.Equal(0, crowd.SimulatedCapes);
    }

    [Fact]
    public void UltraDrawsAThousandPlayersWithSixtyDetailed()
    {
        var crowd = GraphicsPresets.For(GraphicsPreset.Ultra).Crowd;

        Assert.True(crowd.MaxVisiblePlayers >= 1000);
        Assert.Equal(60, crowd.DetailedCharacters);
        Assert.Equal(ShadowCasters.All, crowd.CharacterShadows);
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void NoPresetUsesTemporalAntiAliasingOrFsr2(GraphicsPreset preset)
    {
        var options = GraphicsPresets.For(preset);

        Assert.False(GraphicsRules.Temporal(options));
        Assert.NotEqual(Config.UpscaleMode.Fsr2, options.Upscale);
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void EveryPresetIsAlreadyValid(GraphicsPreset preset)
    {
        var options = GraphicsPresets.For(preset);

        Assert.Equal(options, GraphicsRules.Sanitize(options));
    }

    [Fact]
    public void PresetsGrowMonotonically()
    {
        var order = new[] { GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High, GraphicsPreset.Ultra };
        for (int i = 1; i < order.Length; i++)
        {
            var lower = GraphicsPresets.For(order[i - 1]);
            var higher = GraphicsPresets.For(order[i]);
            Assert.True(higher.Crowd.MaxVisiblePlayers > lower.Crowd.MaxVisiblePlayers);
            Assert.True(higher.Crowd.DetailedCharacters > lower.Crowd.DetailedCharacters);
            Assert.True(higher.Shadows > lower.Shadows);
            Assert.True(higher.FxDistance > lower.FxDistance);
            Assert.True(higher.ObjectDetail >= lower.ObjectDetail);
        }
    }

    [Fact]
    public void HighKeepsTodaysDefaultsWithoutSoftShadows()
    {
        var high = GraphicsPresets.For(GraphicsPreset.High);

        Assert.NotEqual(AoQuality.Off, high.AmbientOcclusion);
        Assert.True(high.Bloom);
        Assert.True(high.Clouds);
        Assert.Equal(Config.AaMode.Msaa2X, high.AntiAlias);
        Assert.Equal(1f, high.ViewDistance);
        Assert.Equal(1f, high.RenderScale);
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
    public void HighShadowsAreBetterThanMedium()
    {
        var medium = GraphicsPresets.Shadows(ShadowQuality.Medium);
        var high = GraphicsPresets.Shadows(ShadowQuality.High);

        Assert.NotEqual(medium, high);
        Assert.True(high.Splits > medium.Splits);
        Assert.True(high.AtlasSize > medium.AtlasSize);
        Assert.True(high.MaxDistance > medium.MaxDistance);
    }

    [Fact]
    public void ChangingAnyOptionMakesTheSelectionCustom()
    {
        var edited = GraphicsPresets.For(GraphicsPreset.High) with { Bloom = false };

        Assert.Equal(GraphicsPreset.Custom, GraphicsPresets.Match(edited));
    }

    [Fact]
    public void ChangingACrowdOptionMakesTheSelectionCustom()
    {
        var medium = GraphicsPresets.For(GraphicsPreset.Medium);
        var edited = medium with { Crowd = medium.Crowd with { EnemyFx = FxQuality.Off } };

        Assert.Equal(GraphicsPreset.Custom, GraphicsPresets.Match(edited));
    }

    [Fact]
    public void NameplateChoicesDoNotBreakThePresetMatch()
    {
        var high = GraphicsPresets.For(GraphicsPreset.High);
        var edited = high with
        {
            Crowd = high.Crowd with { NameplateDistance = 90f, ShowMonsterNames = false, ShowOwnName = false },
        };

        Assert.Equal(GraphicsPreset.High, GraphicsPresets.Match(edited));
    }

    [Fact]
    public void ApplyingAPresetKeepsPersonalNameplateChoices()
    {
        var current = GraphicsPresets.For(GraphicsPreset.High);
        current = current with { Crowd = current.Crowd with { NameplateDistance = 70f, ShowNpcNames = false } };

        var low = GraphicsPresets.Apply(GraphicsPreset.Low, current);

        Assert.Equal(70f, low.Crowd.NameplateDistance);
        Assert.False(low.Crowd.ShowNpcNames);
        Assert.Equal(150, low.Crowd.MaxVisiblePlayers);
        Assert.Equal(GraphicsPreset.Low, GraphicsPresets.Match(low));
    }

    [Fact]
    public void SliderRoundingStillMatchesThePreset()
    {
        var nudged = GraphicsPresets.For(GraphicsPreset.Medium) with { ViewDistance = 0.7500001f, ShadowDistance = 80.0001f };

        Assert.Equal(GraphicsPreset.Medium, GraphicsPresets.Match(nudged));
    }

    [Fact]
    public void ShadowTiersGrowWithQuality()
    {
        var low = GraphicsPresets.Shadows(ShadowQuality.Low);
        var high = GraphicsPresets.Shadows(ShadowQuality.High);
        var ultra = GraphicsPresets.Shadows(ShadowQuality.Ultra);

        Assert.True(low.MaxDistance < high.MaxDistance);
        Assert.True(low.AtlasSize < high.AtlasSize);
        Assert.True(high.AtlasSize <= ultra.AtlasSize);
        Assert.True(low.Filter < high.Filter);
        Assert.True(high.Filter < ultra.Filter);
    }

    [Fact]
    public void LowDrawsAtFullResolutionWhereTheRendererCannotUpscale()
    {
        var low = GraphicsPresets.For(GraphicsPreset.Low);

        Assert.Equal(1f, GraphicsRules.EffectiveScale(low, supported: false));
        Assert.Equal(low.RenderScale, GraphicsRules.EffectiveScale(low, supported: true));
        Assert.Equal(Viewport.Scaling3DModeEnum.Bilinear, GraphicsRules.ScalingMode(low, supported: false));
        Assert.Equal(Viewport.Scaling3DModeEnum.Fsr, GraphicsRules.ScalingMode(low, supported: true));
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void EveryPresetUsesItsShadowTiersDistance(GraphicsPreset preset)
    {
        var options = GraphicsPresets.For(preset);

        Assert.Equal(GraphicsPresets.Shadows(options.Shadows).MaxDistance, options.ShadowDistance);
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

    [Theory]
    [InlineData(GraphicsPreset.High, 2.0, GraphicsPreset.High)]
    [InlineData(GraphicsPreset.High, 60.0, GraphicsPreset.Medium)]
    [InlineData(GraphicsPreset.Low, 2.0, GraphicsPreset.Medium)]
    [InlineData(GraphicsPreset.Low, 60.0, GraphicsPreset.Low)]
    [InlineData(GraphicsPreset.Medium, 30.0, GraphicsPreset.Medium)]
    [InlineData(GraphicsPreset.Medium, 0.0, GraphicsPreset.Medium)]
    public void TheGpuProbeMovesThePickAtMostOneStep(GraphicsPreset adapterPick, double probeMs, GraphicsPreset expected)
    {
        Assert.Equal(expected, GraphicsAutoDetect.Refine(adapterPick, probeMs));
    }

    [Fact]
    public void TheGpuProbeNeverPicksUltra()
    {
        foreach (var pick in new[] { GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High })
            Assert.NotEqual(GraphicsPreset.Ultra, GraphicsAutoDetect.Refine(pick, 0.01));
    }

    [Fact]
    public void FirstRunNeverPicksUltra()
    {
        foreach (AdapterKind kind in System.Enum.GetValues<AdapterKind>())
            Assert.NotEqual(GraphicsPreset.Ultra,
                GraphicsAutoDetect.Pick(kind, "NVIDIA GeForce RTX 5090", 128 * Gigabyte, forwardPlus: true));
    }
}
