using Godot;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class GraphicsSettingsTests
{
    private static GraphicsOptions High => GraphicsPresets.For(GraphicsPreset.High);

    [Theory]
    [InlineData(Config.OthersFxLevel.Full, FxQuality.Full)]
    [InlineData(Config.OthersFxLevel.Reduced, FxQuality.Reduced)]
    [InlineData(Config.OthersFxLevel.Off, FxQuality.Off)]
    public void TheOldOthersEffectsLevelMigratesToAlliesAndEnemies(Config.OthersFxLevel old, FxQuality expected)
    {
        Assert.Equal(expected, SettingsMigration.FxFromOthers(old));
    }

    [Fact]
    public void OldTogglesMigrateToQualityLevels()
    {
        Assert.Equal(AoQuality.Medium, SettingsMigration.AoFromToggle(true));
        Assert.Equal(AoQuality.Off, SettingsMigration.AoFromToggle(false));
        Assert.Equal(FogQuality.Low, SettingsMigration.FogFromToggle(true));
        Assert.Equal(FogQuality.Off, SettingsMigration.FogFromToggle(false));
        Assert.Equal(SettingsMigration.LegacyCapesOn, SettingsMigration.CapesFromToggle(true));
        Assert.Equal(0, SettingsMigration.CapesFromToggle(false));
        Assert.Equal(Config.SyncMode.On, SettingsMigration.SyncFromToggle(true));
        Assert.Equal(Config.SyncMode.Off, SettingsMigration.SyncFromToggle(false));
    }

    [Fact]
    public void TheOldUpscaleQualityBecomesARenderScale()
    {
        Assert.Equal(1f, SettingsMigration.ScaleFromUpscale(Config.UpscaleMode.Off, Config.UpscaleLevel.Performance));
        Assert.Equal(0.77f, SettingsMigration.ScaleFromUpscale(Config.UpscaleMode.Fsr1, Config.UpscaleLevel.UltraQuality));
        Assert.Equal(0.5f, SettingsMigration.ScaleFromUpscale(Config.UpscaleMode.Fsr2, Config.UpscaleLevel.Performance));
    }

    [Theory]
    [InlineData(Config.AaMode.Msaa2X)]
    [InlineData(Config.AaMode.Msaa4X)]
    [InlineData(Config.AaMode.Taa)]
    [InlineData(Config.AaMode.Fxaa)]
    [InlineData(Config.AaMode.Smaa)]
    public void Fsr2ProvidesItsOwnAntiAliasing(Config.AaMode aa)
    {
        var options = High with { Upscale = Config.UpscaleMode.Fsr2, RenderScale = 0.67f, AntiAlias = aa };

        Assert.False(GraphicsRules.AaAllowed(aa, Config.UpscaleMode.Fsr2));
        Assert.Equal(Config.AaMode.Off, GraphicsRules.Sanitize(options).AntiAlias);
    }

    [Fact]
    public void EveryAntiAliasingModeWorksWithoutFsr2()
    {
        foreach (var aa in System.Enum.GetValues<Config.AaMode>())
        {
            Assert.True(GraphicsRules.AaAllowed(aa, Config.UpscaleMode.Off));
            Assert.True(GraphicsRules.AaAllowed(aa, Config.UpscaleMode.Fsr1));
        }
    }

    [Fact]
    public void SupersamplingTurnsTheUpscalerOff()
    {
        var options = High with { RenderScale = 1.5f, Upscale = Config.UpscaleMode.Fsr1 };

        var sane = GraphicsRules.Sanitize(options);

        Assert.Equal(Config.UpscaleMode.Off, sane.Upscale);
        Assert.Equal(1.5f, sane.RenderScale);
        Assert.Equal(Viewport.Scaling3DModeEnum.Bilinear, GraphicsRules.ScalingMode(sane, supported: true));
    }

    [Fact]
    public void OutOfRangeValuesAreClamped()
    {
        var wild = High with
        {
            RenderScale = 9f, ViewDistance = 0f, ObjectDetail = 5f, TerrainDetail = -1f, ShadowDistance = 5000f,
            WeatherDensity = 3f, FxDistance = 1, Anisotropy = Viewport.AnisotropicFiltering.Max,
            Crowd = High.Crowd with { MaxVisiblePlayers = 1, DetailedCharacters = 999, SimulatedCapes = -4 },
        };

        var sane = GraphicsRules.Sanitize(wild);

        Assert.Equal(Config.RenderScaleMax, sane.RenderScale);
        Assert.Equal(Config.ViewDistanceMin, sane.ViewDistance);
        Assert.Equal(Config.DetailMax, sane.ObjectDetail);
        Assert.Equal(Config.DetailMin, sane.TerrainDetail);
        Assert.Equal(Config.ShadowDistanceMax, sane.ShadowDistance);
        Assert.Equal(1f, sane.WeatherDensity);
        Assert.Equal(Config.FxDistanceMin, sane.FxDistance);
        Assert.NotEqual(Viewport.AnisotropicFiltering.Max, sane.Anisotropy);
        Assert.Equal(CrowdSettings.MaxVisiblePlayersMin, sane.Crowd.MaxVisiblePlayers);
        Assert.Equal(CrowdSettings.DetailedCharactersMax, sane.Crowd.DetailedCharacters);
        Assert.Equal(0, sane.Crowd.SimulatedCapes);
    }

    [Fact]
    public void UnknownCrowdEnumsFallBackToSafeValues()
    {
        var crowd = High.Crowd with { EnemyFx = (FxQuality)42, CharacterShadows = (ShadowCasters)9 };

        var sane = CrowdSettings.Clamp(crowd);

        Assert.Equal(FxQuality.Full, sane.EnemyFx);
        Assert.Equal(ShadowCasters.Self, sane.CharacterShadows);
    }

    [Fact]
    public void AntiAliasingModesMapToTheirEngineSettings()
    {
        Assert.Equal(Viewport.Msaa.Msaa4X, GraphicsRules.Msaa(Config.AaMode.Msaa4X));
        Assert.Equal(Viewport.Msaa.Disabled, GraphicsRules.Msaa(Config.AaMode.Smaa));
        Assert.Equal(Viewport.ScreenSpaceAAEnum.Smaa, GraphicsRules.ScreenSpaceAa(Config.AaMode.Smaa));
        Assert.Equal(Viewport.ScreenSpaceAAEnum.Fxaa, GraphicsRules.ScreenSpaceAa(Config.AaMode.Fxaa));
        Assert.Equal(Viewport.ScreenSpaceAAEnum.Disabled, GraphicsRules.ScreenSpaceAa(Config.AaMode.Taa));
    }

    [Fact]
    public void DynamicResolutionUpscalesWithFsr1WhenNoUpscalerIsChosen()
    {
        var options = High with { DynamicResolution = true, Upscale = Config.UpscaleMode.Off };

        Assert.Equal(Viewport.Scaling3DModeEnum.Fsr, GraphicsRules.ScalingMode(options, supported: true));
    }

    [Fact]
    public void LowerTextureQualityBiasesMipsAndShrinksTheSkyReflection()
    {
        Assert.True(GraphicsRules.MipBias(TextureQuality.Low) > GraphicsRules.MipBias(TextureQuality.Medium));
        Assert.Equal(0f, GraphicsRules.MipBias(TextureQuality.High));
        Assert.Equal(Godot.Sky.RadianceSizeEnum.Size32, GraphicsRules.Radiance(TextureQuality.Low));
        Assert.Equal(Godot.Sky.RadianceSizeEnum.Size128, GraphicsRules.Radiance(TextureQuality.High));
    }

    [Fact]
    public void MoreObjectDetailKeepsFullMeshesLonger()
    {
        Assert.Equal(GraphicsRules.MeshLodThresholdPixels, GraphicsRules.MeshLodThreshold(1f));
        Assert.True(GraphicsRules.MeshLodThreshold(1.5f) < GraphicsRules.MeshLodThreshold(0.5f));
        Assert.True(GraphicsRules.MeshLodThreshold(0.01f) <= GraphicsRules.MaxMeshLodThresholdPixels);
    }

    [Fact]
    public void WeatherDensityScalesPrecipitationButNeverToZeroParticles()
    {
        Assert.Equal(2200, GraphicsRules.PrecipAmount(2200, 1f));
        Assert.Equal(1100, GraphicsRules.PrecipAmount(2200, 0.5f));
        Assert.Equal(1, GraphicsRules.PrecipAmount(2200, 0f));
    }

    [Fact]
    public void TheResolutionListStartsWithTheNativeSizeAndFitsTheMonitor()
    {
        var native = new Vector2I(2560, 1440);

        var sizes = DisplayModes.For(native, new Vector2I(1280, 720));

        Assert.Equal(native, sizes[0]);
        Assert.DoesNotContain(new Vector2I(3840, 2160), sizes);
        Assert.Contains(new Vector2I(1920, 1080), sizes);
        Assert.Single(sizes, s => s == native);
    }

    [Fact]
    public void AnUnusualSavedWindowSizeStaysSelectable()
    {
        var sizes = DisplayModes.For(new Vector2I(1920, 1080), new Vector2I(1500, 1000));

        Assert.Contains(new Vector2I(1500, 1000), sizes);
        Assert.DoesNotContain(new Vector2I(4000, 3000), DisplayModes.For(new Vector2I(1920, 1080), new Vector2I(4000, 3000)));
    }

    [Fact]
    public void DisplayChangesAskForConfirmationButVSyncDoesNot()
    {
        var before = new Config.VideoState(Config.VideoMode.Windowed, 0, 1280, 720, Config.SyncMode.On);

        Assert.False(RevertCountdown.NeedsConfirmation(before, before with { Sync = Config.SyncMode.Off }));
        Assert.True(RevertCountdown.NeedsConfirmation(before, before with { Width = 1920, Height = 1080 }));
        Assert.True(RevertCountdown.NeedsConfirmation(before, before with { Mode = Config.VideoMode.Fullscreen }));
        Assert.True(RevertCountdown.NeedsConfirmation(before, before with { Monitor = 1 }));
        var fullscreen = before with { Mode = Config.VideoMode.Fullscreen };
        Assert.False(RevertCountdown.NeedsConfirmation(fullscreen, fullscreen with { Width = 1920 }));
    }

    [Fact]
    public void TheRevertCountdownExpiresOnce()
    {
        var countdown = new RevertCountdown(2);
        countdown.Start();

        Assert.Equal(2, countdown.SecondsLeft);
        Assert.False(countdown.Tick(1.5));
        Assert.Equal(1, countdown.SecondsLeft);
        Assert.True(countdown.Tick(0.6));
        Assert.False(countdown.Active);
        Assert.False(countdown.Tick(5));
    }

    [Fact]
    public void KeepingTheSettingsStopsTheCountdown()
    {
        var countdown = new RevertCountdown(2);
        countdown.Start();
        countdown.Cancel();

        Assert.False(countdown.Tick(3));
    }

    [Theory]
    [InlineData(144, 30, true, 144)]
    [InlineData(144, 30, false, 30)]
    [InlineData(0, 30, false, 30)]
    [InlineData(20, 30, false, 20)]
    [InlineData(144, 0, false, 144)]
    public void TheBackgroundCapAppliesOnlyWhileUnfocused(int foreground, int background, bool focused, int expected)
    {
        Assert.Equal(expected, Config.FrameCapFor(foreground, background, focused));
    }

    [Fact]
    public void FrameRatesMapToTheirCaps()
    {
        Assert.Equal(Config.FpsCap.Fps144, Config.CapFor(144));
        Assert.Equal(Config.FpsCap.Fps165, Config.CapFor(165));
        Assert.Equal(Config.FpsCap.Unlimited, Config.CapFor(0));
        Assert.Equal(Config.FpsCap.Unlimited, Config.CapFor(77));
        Assert.Equal(90, Config.FpsValue(Config.FpsCap.Fps90));
    }

    [Fact]
    public void BenchOverridesAreParsed()
    {
        var plan = BenchPlan.FromArgs(new[] { "--bench-preset=ultra", "--bench-scale=0.75", "--bench-fps=0" })!;

        Assert.Equal(GraphicsPreset.Ultra, plan.Preset);
        Assert.Equal(0.75f, plan.RenderScale);
        Assert.Equal(0, plan.FpsCap);
    }

    [Theory]
    [InlineData("--bench-preset=custom")]
    [InlineData("--bench-preset=2")]
    [InlineData("--bench-preset=extreme")]
    public void UnknownBenchPresetsAreIgnored(string arg)
    {
        Assert.Null(BenchPlan.FromArgs(new[] { arg })!.Preset);
    }

    [Fact]
    public void BenchScaleIsClampedAndMissingOverridesStayUnset()
    {
        var plan = BenchPlan.FromArgs(new[] { "--bench-scale=9", "--bench-fps=99999" })!;
        var plain = BenchPlan.FromArgs(new[] { "--bench-crowd=10" })!;

        Assert.Equal(Config.RenderScaleMax, plan.RenderScale);
        Assert.Equal(BenchPlan.MaxFpsCap, plan.FpsCap);
        Assert.Null(plain.Preset);
        Assert.Null(plain.RenderScale);
        Assert.Null(plain.FpsCap);
    }

    [Fact]
    public void FrameHistoryListsTheOldestFrameFirst()
    {
        var history = new FrameHistory(4);
        var into = new float[4];
        history.Add(1);
        history.Add(9);

        Assert.Equal(9f, history.CopyOldestFirst(into));
        Assert.Equal(new[] { 0f, 0f, 1f, 9f }, into);

        history.Add(3);
        history.Add(4);
        history.Add(5);

        Assert.Equal(9f, history.CopyOldestFirst(into));
        Assert.Equal(new[] { 9f, 3f, 4f, 5f }, into);
        Assert.Equal(4, history.Count);
    }

    [Fact]
    public void TerrainDetailMovesTheLodHandOver()
    {
        float[] starts = { 0f, 250f, 500f };

        var near = RenderRange.Lod(starts, 0, 900f, 0.5f);
        var mid = RenderRange.Lod(starts, 1, 900f, 1.5f);

        Assert.Equal(125f, near.End);
        Assert.Equal(375f, mid.Begin);
        Assert.Equal(750f, mid.End);
    }

    [Theory]
    [InlineData(ShadowQuality.Low, GraphicsPreset.Low)]
    [InlineData(ShadowQuality.Off, GraphicsPreset.Low)]
    [InlineData(ShadowQuality.Medium, GraphicsPreset.Medium)]
    [InlineData(ShadowQuality.High, GraphicsPreset.High)]
    [InlineData(ShadowQuality.Ultra, GraphicsPreset.Ultra)]
    public void AnOldSettingsFileTakesItsNewValuesFromTheClosestPreset(ShadowQuality old, GraphicsPreset closest)
    {
        var current = High with { Crowd = High.Crowd with { NameplateDistance = 70f } };

        var migrated = SettingsMigration.LegacyBase(old, current);
        var preset = GraphicsPresets.For(closest);

        Assert.Equal(old, migrated.Shadows);
        Assert.Equal(GraphicsPresets.Shadows(old).MaxDistance, migrated.ShadowDistance);
        Assert.Equal(preset.ObjectDetail, migrated.ObjectDetail);
        Assert.Equal(preset.Textures, migrated.Textures);
        Assert.Equal(preset.Anisotropy, migrated.Anisotropy);
        Assert.Equal(preset.WeatherDensity, migrated.WeatherDensity);
        Assert.Equal(preset.Crowd.MaxVisiblePlayers, migrated.Crowd.MaxVisiblePlayers);
        Assert.Equal(70f, migrated.Crowd.NameplateDistance);
    }

    [Fact]
    public void ABenchSnapshotKeepsTheSavedValuesUntilItEnds()
    {
        var snapshot = new OverrideSnapshot<int>();

        Assert.Equal(5, snapshot.Persisted(5));
        snapshot.Begin(1);
        snapshot.Begin(2);
        Assert.True(snapshot.Active);
        Assert.Equal(1, snapshot.Persisted(9));
        Assert.Equal(1, snapshot.End());
        Assert.False(snapshot.Active);
        Assert.Equal(9, snapshot.Persisted(9));
    }

    [Fact]
    public void ReleasingABenchSnapshotSavesTheLiveValuesAgain()
    {
        var snapshot = new OverrideSnapshot<int>();
        snapshot.Begin(1);

        snapshot.Release();

        Assert.False(snapshot.Active);
        Assert.Equal(7, snapshot.Persisted(7));
    }

    [Fact]
    public void TheOverlayHotkeyCyclesThroughEveryMode()
    {
        Assert.Equal(PerfOverlayMode.Fps, PerfOverlays.Next(PerfOverlayMode.Off));
        Assert.Equal(PerfOverlayMode.Full, PerfOverlays.Next(PerfOverlayMode.Fps));
        Assert.Equal(PerfOverlayMode.Off, PerfOverlays.Next(PerfOverlayMode.Full));
    }

    [Theory]
    [InlineData(-1, 0, 0, -1)]
    [InlineData(-1, 0, 1, 1)]
    [InlineData(1, 1, 1, 1)]
    [InlineData(1, 1, 0, 0)]
    public void AnUntouchedMonitorChoiceKeepsTheSavedValue(int saved, int shown, int selected, int expected)
    {
        Assert.Equal(expected, DisplayModes.ChosenMonitor(saved, shown, selected));
    }

    [Fact]
    public void AnUntouchedDisplayTabNeedsNoConfirmation()
    {
        var saved = new Config.VideoState(Config.VideoMode.BorderlessFullscreen, Config.CurrentMonitor, 1600, 900, Config.SyncMode.On);
        var collected = saved with { Monitor = DisplayModes.ChosenMonitor(saved.Monitor, 0, 0) };

        Assert.Equal(saved, collected);
        Assert.False(RevertCountdown.NeedsConfirmation(saved, collected));
    }

    [Fact]
    public void ReapplyingTheSameCrowdSettingsDoesNotNotifyListeners()
    {
        int notified = 0;
        void Count() => notified++;
        CrowdSettings.Changed += Count;
        try
        {
            CrowdSettings.Apply(CrowdSettings.Current);
        }
        finally
        {
            CrowdSettings.Changed -= Count;
        }

        Assert.Equal(0, notified);
    }

    [Fact]
    public void TaaNeedsForwardPlus()
    {
        Assert.False(GraphicsRules.AaAvailable(Config.AaMode.Taa, forwardPlus: false));
        Assert.True(GraphicsRules.AaAvailable(Config.AaMode.Taa, forwardPlus: true));
        Assert.True(GraphicsRules.AaAvailable(Config.AaMode.Fxaa, forwardPlus: false));
    }

    [Theory]
    [InlineData(144, 60.0, true, 1000.0 / 60.0)]
    [InlineData(200, 0.0, false, 1000.0 / 200.0)]
    [InlineData(0, 0.0, false, 1000.0 / ResolutionGovernor.FallbackTargetFps)]
    public void TheOverlayBudgetIsTheTargetFrameTime(int cap, double refresh, bool vsync, double frameMs)
    {
        Assert.Equal(frameMs, ResolutionGovernor.FrameMs(cap, refresh, vsync), 6);
    }

    [Fact]
    public void BenchFrameCapsOutsideTheMenuChoicesAreKept()
    {
        var plan = BenchPlan.FromArgs(new[] { "--bench-fps=200", "--bench-crowd=1500" })!;

        Assert.Equal(200, plan.FpsCap);
        Assert.Equal(1500, plan.Crowd);
        Assert.Equal(2000, BenchPlan.MaxCrowd);
    }

    [Fact]
    public void DynamicResolutionMayKeepASupersampledScale()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1.5f, 0);

        Assert.Equal(1.5f, governor.Scale, 3);
    }
}
