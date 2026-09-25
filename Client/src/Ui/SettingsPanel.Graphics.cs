using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class SettingsPanel
{
    private const double FractionStep = 0.05;
    private const double PlayersStep = 50;
    private const double DetailedStep = 5;
    private const double DistanceStep = 10;
    private const double CapesStep = 1;
    private const int ValueLabelWidth = 64;
    private const int ResolutionLabelWidth = 128;
    private const float SliderHeight = 18f;
    private const float HintAlpha = 0.85f;
    private const int HintFontSize = 12;

    private static readonly (GraphicsPreset Value, string Label)[] PresetChoices =
    {
        (GraphicsPreset.Low, "Low"), (GraphicsPreset.Medium, "Medium"), (GraphicsPreset.High, "High"),
        (GraphicsPreset.Ultra, "Ultra"), (GraphicsPreset.Custom, "Custom"),
    };

    private static readonly (ShadowQuality Value, string Label)[] ShadowChoices =
    {
        (ShadowQuality.Off, "Off"), (ShadowQuality.Low, "Low"), (ShadowQuality.Medium, "Medium"),
        (ShadowQuality.High, "High"), (ShadowQuality.Ultra, "Ultra"),
    };

    private static readonly (TextureQuality Value, string Label)[] TextureChoices =
    {
        (TextureQuality.Low, "Low"), (TextureQuality.Medium, "Medium"), (TextureQuality.High, "High"),
    };

    private static readonly (Viewport.AnisotropicFiltering Value, string Label)[] AnisotropyChoices =
    {
        (Viewport.AnisotropicFiltering.Disabled, "Off"), (Viewport.AnisotropicFiltering.Anisotropy2X, "2x"),
        (Viewport.AnisotropicFiltering.Anisotropy4X, "4x"), (Viewport.AnisotropicFiltering.Anisotropy8X, "8x"),
        (Viewport.AnisotropicFiltering.Anisotropy16X, "16x"),
    };

    private static readonly (AoQuality Value, string Label)[] AoChoices =
    {
        (AoQuality.Off, "Off"), (AoQuality.Low, "Low"), (AoQuality.Medium, "Medium"), (AoQuality.High, "High"),
    };

    private static readonly (FogQuality Value, string Label)[] FogChoices =
    {
        (FogQuality.Off, "Off"), (FogQuality.Low, "Low"), (FogQuality.High, "High"),
    };

    private static readonly (ShadowCasters Value, string Label)[] CasterChoices =
    {
        (ShadowCasters.Off, "Off"), (ShadowCasters.Self, "Only Mine"), (ShadowCasters.Party, "My Party"),
        (ShadowCasters.All, "Everyone"),
    };

    private static readonly (FxQuality Value, string Label)[] FxChoices =
    {
        (FxQuality.Full, "Full"), (FxQuality.Reduced, "Reduced"), (FxQuality.Minimal, "Minimal"), (FxQuality.Off, "Off"),
    };

    private static readonly (Config.AaMode Value, string Label)[] AaChoices =
    {
        (Config.AaMode.Off, "Off"), (Config.AaMode.Fxaa, "FXAA"), (Config.AaMode.Smaa, "SMAA"),
        (Config.AaMode.Msaa2X, "MSAA 2x"), (Config.AaMode.Msaa4X, "MSAA 4x"), (Config.AaMode.Taa, "TAA"),
    };

    private static readonly (Config.UpscaleMode Value, string Label)[] UpscaleChoices =
    {
        (Config.UpscaleMode.Off, "Off"), (Config.UpscaleMode.Fsr1, "FSR 1.0"), (Config.UpscaleMode.Fsr2, "FSR 2.2"),
    };

    private GraphicsOptions _draft;
    private readonly List<Action> _refreshers = new();
    private bool _refreshing;
    private OptionButton _preset = null!;
    private OptionButton _aa = null!;
    private OptionButton _upscale = null!;
    private Label _internalRes = null!;
    private Label _temporalHint = null!;
    private CheckButton _fxAmbient = null!, _fxNumbers = null!, _fxCombatLog = null!;
    private HSlider _brightness = null!, _contrast = null!;

    private Control BuildPresetRow()
    {
        _preset = new OptionButton();
        foreach (var (preset, label) in PresetChoices)
            _preset.AddItem(label, (int)preset);
        _preset.SetItemDisabled(_preset.GetItemIndex((int)GraphicsPreset.Custom), true);
        _preset.ItemSelected += i =>
        {
            var preset = (GraphicsPreset)_preset.GetItemId((int)i);
            if (preset == GraphicsPreset.Custom) return;
            _draft = GraphicsPresets.Apply(preset, _draft);
            Refresh();
        };
        var row = Row("Quality Preset", _preset);
        row.TooltipText = "Sets every graphics, character and effect option at once. "
                          + "Changing any of them afterwards shows Custom.";
        return row;
    }

    private void BuildGraphicsTab(VBoxContainer vb)
    {
        vb.AddChild(SliderRow("View Distance", Config.ViewDistanceMin, Config.ViewDistanceMax, FractionStep,
            o => o.ViewDistance, (o, v) => o with { ViewDistance = v }, Percent,
            "How far terrain, objects and characters draw."));
        vb.AddChild(SliderRow("Object Detail", Config.DetailMin, Config.DetailMax, FractionStep,
            o => o.ObjectDetail, (o, v) => o with { ObjectDetail = v }, Percent,
            "How far small scenery such as trees, rocks and fences stays visible, and how early models simplify."));
        vb.AddChild(SliderRow("Terrain Detail", Config.DetailMin, Config.DetailMax, FractionStep,
            o => o.TerrainDetail, (o, v) => o with { TerrainDetail = v }, Percent,
            "How far the ground keeps its full shape before switching to simpler versions."));
        vb.AddChild(ChoiceRow("Shadows", ShadowChoices, o => o.Shadows, (o, v) => o with { Shadows = v },
            "Ultra adds soft shadows that widen with distance from the caster, at a high cost."));
        vb.AddChild(SliderRow("Shadow Distance", Config.ShadowDistanceMin, Config.ShadowDistanceMax,
            Config.ShadowDistanceStep, o => o.ShadowDistance, (o, v) => o with { ShadowDistance = v }, Meters,
            "How far from the camera the sun still casts shadows."));
        vb.AddChild(ChoiceRow("Texture Quality", TextureChoices, o => o.Textures, (o, v) => o with { Textures = v },
            "Lower values use smaller texture levels and a smaller sky reflection, saving video memory."));
        vb.AddChild(ChoiceRow("Anisotropic Filtering", AnisotropyChoices, o => o.Anisotropy,
            (o, v) => o with { Anisotropy = v }, "Keeps ground textures sharp at shallow viewing angles."));
        vb.AddChild(ChoiceRow("Ambient Occlusion", AoChoices, o => o.AmbientOcclusion,
            (o, v) => o with { AmbientOcclusion = v }, "Darkens creases and contact points."));
        vb.AddChild(ChoiceRow("Volumetric Fog", FogChoices, o => o.VolumetricFog,
            (o, v) => o with { VolumetricFog = v }, "Light shafts and depth haze. High costs a lot of frame time."));
        vb.AddChild(ToggleRow("Clouds", o => o.Clouds, (o, v) => o with { Clouds = v }));
        vb.AddChild(ToggleRow("Water Refraction", o => o.WaterRefraction, (o, v) => o with { WaterRefraction = v },
            "Bends the view of the river bed through the water surface."));
        vb.AddChild(SliderRow("Weather Density", 0f, 1f, FractionStep, o => o.WeatherDensity,
            (o, v) => o with { WeatherDensity = v }, Percent, "How many rain drops and snow flakes fall."));
        vb.AddChild(ToggleRow("Bloom", o => o.Bloom, (o, v) => o with { Bloom = v }));
        vb.AddChild(ToneRow("Brightness", out _brightness, Config.Brightness));
        vb.AddChild(ToneRow("Contrast", out _contrast, Config.Contrast));
    }

    private void BuildCharactersTab(VBoxContainer vb)
    {
        vb.AddChild(SliderRow("Visible Players", CrowdSettings.MaxVisiblePlayersMin, CrowdSettings.MaxVisiblePlayersMax,
            PlayersStep, o => o.Crowd.MaxVisiblePlayers, (o, v) => o with { Crowd = o.Crowd with { MaxVisiblePlayers = (int)v } },
            Count, "The most other players drawn at once. The nearest ones are kept."));
        vb.AddChild(SliderRow("Detailed Characters", CrowdSettings.DetailedCharactersMin, CrowdSettings.DetailedCharactersMax,
            DetailedStep, o => o.Crowd.DetailedCharacters,
            (o, v) => o with { Crowd = o.Crowd with { DetailedCharacters = (int)v } }, Count,
            "How many nearby players get full animation and equipment detail. The rest are drawn as a light crowd."));
        vb.AddChild(SliderRow("Character Distance", CrowdSettings.CharacterDistanceMin, CrowdSettings.CharacterDistanceMax,
            DistanceStep, o => o.Crowd.CharacterDistance,
            (o, v) => o with { Crowd = o.Crowd with { CharacterDistance = v } }, Meters,
            "How far away other characters are still drawn."));
        vb.AddChild(ChoiceRow("Character Shadows", CasterChoices, o => o.Crowd.CharacterShadows,
            (o, v) => o with { Crowd = o.Crowd with { CharacterShadows = v } },
            "Which characters cast shadows on the ground."));
        vb.AddChild(SliderRow("Simulated Capes", 0, CrowdSettings.SimulatedCapesMax, CapesStep,
            o => o.Crowd.SimulatedCapes, (o, v) => o with { Crowd = o.Crowd with { SimulatedCapes = (int)v } },
            CapesText, "How many of the nearest clan capes move as cloth. The others hang still."));
    }

    private void BuildEffectsTab(VBoxContainer vb)
    {
        vb.AddChild(Row("World Effects", _fxAmbient = new CheckButton { ButtonPressed = Config.FxAmbient }));
        vb.AddChild(SliderRow("Effect Distance", Config.FxDistanceMin, Config.FxDistanceMax, Config.FxDistanceStep,
            o => o.FxDistance, (o, v) => o with { FxDistance = (int)v }, Meters,
            "How far away skill and world effects are drawn."));
        vb.AddChild(SliderRow("Particle Density", CrowdSettings.ParticleDensityMin, CrowdSettings.ParticleDensityMax,
            FractionStep, o => o.Crowd.ParticleDensity,
            (o, v) => o with { Crowd = o.Crowd with { ParticleDensity = v } }, Percent,
            "How many particles each effect emits."));
        vb.AddChild(ChoiceRow("Your Effects", FxChoices, o => o.Crowd.SelfFx,
            (o, v) => o with { Crowd = o.Crowd with { SelfFx = v } }));
        vb.AddChild(ChoiceRow("Party Effects", FxChoices, o => o.Crowd.PartyFx,
            (o, v) => o with { Crowd = o.Crowd with { PartyFx = v } }));
        vb.AddChild(ChoiceRow("Allied Effects", FxChoices, o => o.Crowd.AllyFx,
            (o, v) => o with { Crowd = o.Crowd with { AllyFx = v } },
            "Effects of other players from your nation outside your party."));
        vb.AddChild(ChoiceRow("Enemy Effects", FxChoices, o => o.Crowd.EnemyFx,
            (o, v) => o with { Crowd = o.Crowd with { EnemyFx = v } },
            "Effects of players from the enemy nation. Keeping these visible shows incoming attacks."));
        vb.AddChild(Row("Damage Numbers", _fxNumbers = new CheckButton { ButtonPressed = Config.DamageNumbers }));
        vb.AddChild(Row("Combat Log", _fxCombatLog = new CheckButton { ButtonPressed = Config.CombatLog }));
    }

    private HBoxContainer RenderScaleRow()
    {
        var row = SliderRow("Render Scale", Config.RenderScaleMin, Config.RenderScaleMax, Config.RenderScaleStep,
            o => o.RenderScale, (o, v) => o with { RenderScale = v }, Percent,
            "Resolution of the 3D world relative to the window. Below 100% runs faster, "
            + "above 100% supersamples for a sharper image. The interface always stays sharp.");
        _internalRes = new Label { CustomMinimumSize = new Vector2(ResolutionLabelWidth, 0) };
        row.AddChild(_internalRes);
        row.Visible = Config.UpscaleSupported;
        return row;
    }

    private void BuildRenderRows(VBoxContainer vb)
    {
        vb.AddChild(RenderScaleRow());
        var upscaleRow = ChoiceRow("Upscaler", UpscaleChoices, o => o.Upscale, (o, v) => o with { Upscale = v },
            out _upscale,
            "How the world is scaled up to the window below 100% render scale. FSR 1.0 is the safe choice in crowds.");
        upscaleRow.Visible = Config.UpscaleSupported;
        vb.AddChild(upscaleRow);
        var aaRow = ChoiceRow("Anti-Aliasing", AaChoices, o => o.AntiAlias, (o, v) => o with { AntiAlias = v },
            out _aa, "Smooths jagged edges. MSAA is the sharpest in crowds; FXAA and SMAA are cheap.");
        vb.AddChild(aaRow);
        _temporalHint = Hint("FSR 2.2 and TAA blend frames over time. Large crowds carry no motion data, "
                             + "so they may leave faint trails; FSR 1.0 with MSAA or SMAA avoids it.");
        vb.AddChild(_temporalHint);
        vb.AddChild(ToggleRow("Dynamic Resolution", o => o.DynamicResolution, (o, v) => o with { DynamicResolution = v },
            "Lowers the 3D resolution while the graphics card cannot keep up and raises it again when it can."));
    }

    private static Label Hint(string text)
    {
        var hint = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        hint.AddThemeFontSizeOverride("font_size", HintFontSize);
        hint.AddThemeColorOverride("font_color", new Color(UiTheme.TextLo, HintAlpha));
        return hint;
    }

    private HBoxContainer ChoiceRow<T>(string label, (T Value, string Label)[] choices, Func<GraphicsOptions, T> get,
        Func<GraphicsOptions, T, GraphicsOptions> set, string? hint = null) where T : struct, Enum =>
        ChoiceRow(label, choices, get, set, out _, hint);

    private HBoxContainer ChoiceRow<T>(string label, (T Value, string Label)[] choices, Func<GraphicsOptions, T> get,
        Func<GraphicsOptions, T, GraphicsOptions> set, out OptionButton option, string? hint = null)
        where T : struct, Enum
    {
        var made = new OptionButton();
        foreach (var (value, text) in choices)
            made.AddItem(text, Convert.ToInt32(value));
        made.ItemSelected += i =>
        {
            var chosen = (T)Enum.ToObject(typeof(T), made.GetItemId((int)i));
            Edit(o => set(o, chosen));
        };
        _refreshers.Add(() => made.Selected = made.GetItemIndex(Convert.ToInt32(get(_draft))));
        option = made;
        var row = Row(label, made);
        if (hint != null) row.TooltipText = hint;
        return row;
    }

    private HBoxContainer SliderRow(string label, double min, double max, double step, Func<GraphicsOptions, float> get,
        Func<GraphicsOptions, float, GraphicsOptions> set, Func<float, string> format, string? hint = null)
    {
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step, CustomMinimumSize = new Vector2(0, SliderHeight),
        };
        var value = new Label { CustomMinimumSize = new Vector2(ValueLabelWidth, 0) };
        slider.ValueChanged += v =>
        {
            value.Text = format((float)v);
            Edit(o => set(o, (float)v));
        };
        _refreshers.Add(() =>
        {
            float current = get(_draft);
            slider.SetValueNoSignal(current);
            value.Text = format(current);
        });
        var row = Row(label, slider);
        row.AddChild(value);
        if (hint != null) row.TooltipText = hint;
        return row;
    }

    private HBoxContainer ToggleRow(string label, Func<GraphicsOptions, bool> get,
        Func<GraphicsOptions, bool, GraphicsOptions> set, string? hint = null)
    {
        var toggle = new CheckButton();
        toggle.Toggled += on => Edit(o => set(o, on));
        _refreshers.Add(() => toggle.SetPressedNoSignal(get(_draft)));
        var row = Row(label, toggle);
        if (hint != null) row.TooltipText = hint;
        return row;
    }

    private static HBoxContainer ToneRow(string label, out HSlider slider, float value)
    {
        slider = new HSlider
        {
            MinValue = Config.ToneMin, MaxValue = Config.ToneMax, Step = Config.ToneStep, Value = value,
            CustomMinimumSize = new Vector2(0, SliderHeight),
        };
        var readout = new Label { Text = Percent(value), CustomMinimumSize = new Vector2(ValueLabelWidth, 0) };
        slider.ValueChanged += v => readout.Text = Percent((float)v);
        var row = Row(label, slider);
        row.AddChild(readout);
        return row;
    }

    private void Edit(Func<GraphicsOptions, GraphicsOptions> change)
    {
        if (_refreshing) return;
        var edited = change(_draft);
        _draft = GraphicsRules.Sanitize(edited);
        if (_draft != edited) Refresh();
        else SyncDependents();
    }

    private void Refresh()
    {
        _refreshing = true;
        foreach (var refresh in _refreshers) refresh();
        _refreshing = false;
        SyncDependents();
    }

    private void SyncDependents()
    {
        _preset.Selected = _preset.GetItemIndex((int)GraphicsPresets.Match(_draft));
        foreach (var (aa, _) in AaChoices)
            _aa.SetItemDisabled(_aa.GetItemIndex((int)aa),
                !GraphicsRules.AaAllowed(aa, _draft.Upscale) || !GraphicsRules.AaAvailable(aa, Config.UpscaleSupported));
        foreach (var (upscale, _) in UpscaleChoices)
            _upscale.SetItemDisabled(_upscale.GetItemIndex((int)upscale),
                !GraphicsRules.UpscaleAllowed(upscale, _draft.RenderScale));
        _temporalHint.Visible = GraphicsRules.Temporal(_draft);
        var target = GetWindow().Size;
        float scale = GraphicsRules.EffectiveScale(_draft, Config.UpscaleSupported);
        _internalRes.Text = $"{target.X * scale:0} x {target.Y * scale:0}";
    }

    private static string Percent(float fraction) => $"{fraction * 100f:F0}%";

    private static string Meters(float meters) => $"{meters:0} m";

    private static string Count(float count) => $"{count:0}";

    private static string CapesText(float count) => count < 1f ? "Off" : $"{count:0}";
}
