using Godot;

namespace LibreKO;

public partial class SettingsPanel
{
    private const double ViewDistanceStep = 0.05;

    private static readonly (GraphicsPreset Preset, string Label)[] PresetChoices =
    {
        (GraphicsPreset.Low, "Low"), (GraphicsPreset.Medium, "Medium"), (GraphicsPreset.High, "High"),
        (GraphicsPreset.Ultra, "Ultra"), (GraphicsPreset.Custom, "Custom"),
    };

    private static readonly (ShadowQuality Quality, string Label)[] ShadowChoices =
    {
        (ShadowQuality.Off, "Off"), (ShadowQuality.Low, "Low"), (ShadowQuality.Medium, "Medium"),
        (ShadowQuality.High, "High"), (ShadowQuality.Ultra, "Ultra"),
    };

    private static readonly (Config.OthersFxLevel Level, string Label)[] OthersFxChoices =
    {
        (Config.OthersFxLevel.Full, "Full"), (Config.OthersFxLevel.Reduced, "Reduced"), (Config.OthersFxLevel.Off, "Off"),
    };

    private OptionButton _preset = null!;
    private OptionButton _shadows = null!;
    private CheckButton _ssao = null!, _volFog = null!, _bloom = null!, _clouds = null!;
    private CheckButton _waterRefraction = null!, _capes = null!, _dynamicRes = null!;
    private OptionButton _aa = null!;
    private OptionButton _upscale = null!;
    private OptionButton _upscaleQuality = null!;
    private HSlider _viewDistance = null!;
    private CheckButton _fxAmbient = null!, _fxNumbers = null!, _fxCombatLog = null!;
    private HSlider _fxDistance = null!;
    private OptionButton _othersFx = null!;
    private Label _internalRes = null!;
    private bool _presetSync = true;

    private void BuildGraphicsTab(VBoxContainer vb)
    {
        var presetRow = Row("Preset", _preset = new OptionButton());
        foreach (var (preset, label) in PresetChoices)
            _preset.AddItem(label, (int)preset);
        _preset.SetItemDisabled(_preset.GetItemIndex((int)GraphicsPreset.Custom), true);
        _preset.ItemSelected += i => ApplyPreset((GraphicsPreset)_preset.GetItemId((int)i));
        presetRow.TooltipText = "Sets every graphics option at once. Changing any option afterwards shows Custom.";
        vb.AddChild(presetRow);

        _viewDistance = new HSlider
        {
            MinValue = Config.ViewDistanceMin, MaxValue = Config.ViewDistanceMax, Step = ViewDistanceStep,
            Value = Config.ViewDistance, CustomMinimumSize = new Vector2(0, 18),
        };
        var viewValue = new Label
        {
            Text = ViewDistanceText(Config.ViewDistance),
            CustomMinimumSize = new Vector2(52, 0),
        };
        _viewDistance.ValueChanged += v =>
        {
            viewValue.Text = ViewDistanceText((float)v);
            SyncPreset();
        };
        var viewRow = Row("View Distance", _viewDistance);
        viewRow.AddChild(viewValue);
        viewRow.TooltipText = "How far terrain, objects and characters draw. Lower values run faster on phones.";
        vb.AddChild(viewRow);

        var shadowRow = Row("Shadows", _shadows = Choice(ShadowChoices, Config.ShadowLevel));
        shadowRow.TooltipText = "Ultra adds soft shadows that widen with distance from the caster, at a high cost.";
        vb.AddChild(shadowRow);

        _ssao = Toggle(vb, "Ambient Occlusion", Config.Ssao);
        _volFog = Toggle(vb, "Volumetric Fog", Config.VolumetricFog);
        _bloom = Toggle(vb, "Bloom", Config.Bloom);
        _clouds = Toggle(vb, "Clouds", Config.Clouds);
        _waterRefraction = Toggle(vb, "Water Refraction", Config.WaterRefraction,
            "Bends the view of the river bed through the water surface.");
        _capes = Toggle(vb, "Clan Capes", Config.Capes,
            "Simulated cloth on every player in range. Costs a lot of frame time.");

        vb.AddChild(Row("Anti-Aliasing", _aa = new OptionButton()));
        foreach (var (label, id) in new[] { ("Off", 0), ("FXAA", 1), ("MSAA 2x", 2), ("MSAA 4x", 3) })
            _aa.AddItem(label, id);
        _aa.Selected = (int)Config.AntiAlias;
        _aa.ItemSelected += _ => SyncPreset();

        var upscaleRow = Row("Upscaling", _upscale = new OptionButton());
        foreach (var (label, id) in new[] { ("Off", 0), ("FSR 1.0", 1), ("FSR 2.2", 2) })
            _upscale.AddItem(label, id);
        _upscale.Selected = (int)Config.Upscale;
        _upscale.Disabled = !Config.UpscaleSupported;
        upscaleRow.TooltipText = Config.UpscaleSupported
            ? "Renders the world below screen resolution and upscales it. The interface stays sharp. "
              + "FSR 2.2 is sharper but can smear fast-moving effects."
            : "Not available on this renderer.";
        vb.AddChild(upscaleRow);

        var qualityRow = Row("Upscale Quality", _upscaleQuality = new OptionButton());
        foreach (var (label, id) in new[]
                 {
                     ("Ultra Quality", 0), ("Quality", 1), ("Balanced", 2),
                     ("Performance", 3), ("Ultra Performance", 4),
                 })
            _upscaleQuality.AddItem(label, id);
        _upscaleQuality.Selected = (int)Config.UpscaleQuality;
        _internalRes = new Label { CustomMinimumSize = new Vector2(120, 0) };
        _upscaleQuality.ItemSelected += _ =>
        {
            ShowInternalRes();
            SyncPreset();
        };
        _upscale.ItemSelected += _ =>
        {
            SyncUpscaleQuality();
            SyncPreset();
        };
        SyncUpscaleQuality();
        qualityRow.AddChild(_internalRes);
        qualityRow.TooltipText = "How far below screen resolution the world is drawn before upscaling.";
        vb.AddChild(qualityRow);

        _dynamicRes = Toggle(vb, "Dynamic Resolution", Config.DynamicResolution,
            "Lowers the 3D resolution while the graphics card cannot keep up and raises it again when it can. "
            + "The interface stays sharp.");
    }

    private void BuildEffectsTab(VBoxContainer vb)
    {
        vb.AddChild(Row("World Effects", _fxAmbient = new CheckButton { ButtonPressed = Config.FxAmbient }));
        _fxDistance = new HSlider
        {
            MinValue = Config.FxDistanceMin, MaxValue = Config.FxDistanceMax, Step = Config.FxDistanceStep,
            Value = Config.FxDistance, CustomMinimumSize = new Vector2(0, 18),
        };
        var dist = new Label { Text = $"{Config.FxDistance} m", CustomMinimumSize = new Vector2(52, 0) };
        _fxDistance.ValueChanged += v =>
        {
            dist.Text = $"{(int)v} m";
            SyncPreset();
        };
        var distRow = Row("Effect Distance", _fxDistance);
        distRow.AddChild(dist);
        vb.AddChild(distRow);

        var othersRow = Row("Other Players' Effects", _othersFx = Choice(OthersFxChoices, Config.OthersFx));
        othersRow.TooltipText = "How much of other players' skill effects to draw. Your own always show in full.";
        vb.AddChild(othersRow);

        vb.AddChild(Row("Damage Numbers", _fxNumbers = new CheckButton { ButtonPressed = Config.DamageNumbers }));
        vb.AddChild(Row("Combat Log", _fxCombatLog = new CheckButton { ButtonPressed = Config.CombatLog }));

        _presetSync = false;
        SyncPreset();
    }

    private OptionButton Choice<T>((T Value, string Label)[] choices, T selected) where T : struct, System.Enum
    {
        var option = new OptionButton();
        foreach (var (value, label) in choices)
            option.AddItem(label, System.Convert.ToInt32(value));
        option.Selected = option.GetItemIndex(System.Convert.ToInt32(selected));
        option.ItemSelected += _ => SyncPreset();
        return option;
    }

    private CheckButton Toggle(VBoxContainer vb, string label, bool on, string? hint = null)
    {
        var toggle = new CheckButton { ButtonPressed = on };
        toggle.Toggled += _ => SyncPreset();
        var row = Row(label, toggle);
        if (hint != null) row.TooltipText = hint;
        vb.AddChild(row);
        return toggle;
    }

    private void SyncUpscaleQuality()
    {
        _upscaleQuality.Disabled = _upscale.Selected == (int)Config.UpscaleMode.Off || !Config.UpscaleSupported;
        ShowInternalRes();
    }

    private void ShowInternalRes()
    {
        var target = GetWindow().Size;
        float s = Config.ScaleFor((Config.UpscaleLevel)_upscaleQuality.Selected);
        _internalRes.Text = _upscaleQuality.Disabled ? "—" : $"{target.X * s:0} x {target.Y * s:0}";
    }

    private GraphicsOptions CollectGraphics() => new(
        (ShadowQuality)_shadows.GetSelectedId(),
        _ssao.ButtonPressed, _volFog.ButtonPressed, _bloom.ButtonPressed, _clouds.ButtonPressed,
        _capes.ButtonPressed, _waterRefraction.ButtonPressed, _dynamicRes.ButtonPressed,
        (Config.AaMode)_aa.Selected, (Config.UpscaleMode)_upscale.Selected,
        (Config.UpscaleLevel)_upscaleQuality.Selected,
        (float)_viewDistance.Value, (int)_fxDistance.Value, (Config.OthersFxLevel)_othersFx.GetSelectedId());

    private void ApplyPreset(GraphicsPreset preset)
    {
        if (preset == GraphicsPreset.Custom) return;
        var o = GraphicsPresets.For(preset);
        _presetSync = true;
        _shadows.Selected = _shadows.GetItemIndex((int)o.Shadows);
        _ssao.ButtonPressed = o.Ssao;
        _volFog.ButtonPressed = o.VolumetricFog;
        _bloom.ButtonPressed = o.Bloom;
        _clouds.ButtonPressed = o.Clouds;
        _capes.ButtonPressed = o.Capes;
        _waterRefraction.ButtonPressed = o.WaterRefraction;
        _dynamicRes.ButtonPressed = o.DynamicResolution;
        _aa.Selected = (int)o.AntiAlias;
        _upscale.Selected = (int)o.Upscale;
        _upscaleQuality.Selected = (int)o.UpscaleQuality;
        _viewDistance.Value = o.ViewDistance;
        _fxDistance.Value = o.FxDistance;
        _othersFx.Selected = _othersFx.GetItemIndex((int)o.OthersFx);
        SyncUpscaleQuality();
        _presetSync = false;
        SyncPreset();
    }

    private void SyncPreset()
    {
        if (_presetSync) return;
        _preset.Selected = _preset.GetItemIndex((int)GraphicsPresets.Match(CollectGraphics()));
    }

    private static string ViewDistanceText(float scale) => $"{scale * 100f:F0}%";
}
