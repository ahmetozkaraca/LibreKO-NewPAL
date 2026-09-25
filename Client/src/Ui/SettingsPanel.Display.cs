using System;
using Godot;

namespace LibreKO;

public partial class SettingsPanel
{
    private const int CountdownFontSize = 18;
    private const int CountdownSeparation = 14;
    private const int CountdownMargin = 24;
    private const float ConfirmDimAlpha = 0.55f;

    private static readonly (Config.SyncMode Value, string Label)[] SyncChoices =
    {
        (Config.SyncMode.Off, "Off"), (Config.SyncMode.On, "On"), (Config.SyncMode.Adaptive, "Adaptive"),
        (Config.SyncMode.Mailbox, "Fast (Mailbox)"),
    };

    private static readonly (Config.FpsCap Value, string Label)[] FpsChoices =
    {
        (Config.FpsCap.Unlimited, "Unlimited"), (Config.FpsCap.Fps30, "30"), (Config.FpsCap.Fps60, "60"),
        (Config.FpsCap.Fps90, "90"), (Config.FpsCap.Fps120, "120"), (Config.FpsCap.Fps144, "144"),
        (Config.FpsCap.Fps165, "165"), (Config.FpsCap.Fps240, "240"),
    };

    private static readonly (PerfOverlayMode Value, string Label)[] OverlayChoices =
    {
        (PerfOverlayMode.Off, "Off"), (PerfOverlayMode.Fps, "Frame Rate"), (PerfOverlayMode.Full, "Full"),
    };

    private OptionButton _mode = null!;
    private OptionButton _monitor = null!;
    private int _shownMonitor;
    private OptionButton _res = null!;
    private OptionButton _vsync = null!;
    private OptionButton _fps = null!;
    private OptionButton _backgroundFps = null!;
    private OptionButton _overlay = null!;
    private Vector2I[] _resolutions = Array.Empty<Vector2I>();
    private readonly RevertCountdown _countdown = new(RevertCountdown.DefaultSeconds);
    private Config.VideoState _revertTo;
    private Control? _confirm;
    private Label? _confirmText;

    private void BuildDisplayTab(VBoxContainer vb)
    {
        vb.AddChild(Row("Language", _language = new OptionButton()));
        foreach (var (language, label) in LanguageChoices)
            _language.AddItem(label, (int)language);
        _language.Selected = Array.FindIndex(LanguageChoices, c => c.Language == Config.Language);
        if (_language.Selected < 0)
            _language.Selected = 0;

        var windowRow = Row("Window", _mode = new OptionButton());
        windowRow.Visible = Platform.PointerUi;
        vb.AddChild(windowRow);
        _mode.AddItem("Windowed", (int)Config.VideoMode.Windowed);
        _mode.AddItem("Borderless Fullscreen", (int)Config.VideoMode.BorderlessFullscreen);
        _mode.AddItem("Fullscreen", (int)Config.VideoMode.Fullscreen);
        _mode.Selected = _mode.GetItemIndex((int)Config.WindowMode);
        _mode.ItemSelected += _ => SyncResolutionEnabled();

        var monitorRow = Row("Monitor", _monitor = new OptionButton());
        monitorRow.Visible = Platform.PointerUi && DisplayServer.GetScreenCount() > 1;
        vb.AddChild(monitorRow);
        int screens = DisplayServer.GetScreenCount();
        for (int i = 0; i < screens; i++)
        {
            var size = DisplayServer.ScreenGetSize(i);
            _monitor.AddItem($"{i + 1}: {size.X} x {size.Y}", i);
        }
        int monitor = Config.Monitor >= 0 && Config.Monitor < screens ? Config.Monitor : DisplayServer.WindowGetCurrentScreen();
        _monitor.Selected = _monitor.GetItemIndex(monitor);
        _shownMonitor = monitor;
        _monitor.ItemSelected += _ => FillResolutions(Config.WinWidth, Config.WinHeight);

        var resRow = Row("Resolution", _res = new OptionButton());
        resRow.Visible = Platform.PointerUi;
        resRow.TooltipText = "Window size. The fullscreen modes always use the monitor's own resolution; "
                             + "lower the render scale to run faster there.";
        vb.AddChild(resRow);
        FillResolutions(Config.WinWidth, Config.WinHeight);
        SyncResolutionEnabled();

        var vsyncRow = Row("V-Sync", _vsync = EnumOption(SyncChoices, Config.VSyncMode));
        vsyncRow.Visible = Platform.PointerUi;
        vsyncRow.TooltipText = "Matches frames to the monitor to stop tearing. Adaptive tears only when a frame is late; "
                               + "Fast shows the newest frame without tearing where the driver supports it.";
        vb.AddChild(vsyncRow);
        vb.AddChild(Row("FPS Limit", _fps = EnumOption(FpsChoices, Config.FpsLimit)));
        var backgroundRow = Row("Background FPS", _backgroundFps = EnumOption(FpsChoices, Config.BackgroundFps));
        backgroundRow.TooltipText = "Frame rate while the game window is not focused.";
        backgroundRow.Visible = Platform.PointerUi;
        vb.AddChild(backgroundRow);
        BuildRenderRows(vb);
    }

    private void BuildInterfaceTab(VBoxContainer vb)
    {
        _uiScale = new HSlider
        {
            MinValue = Config.UiScaleMin, MaxValue = Config.UiScaleMax, Step = Config.UiScaleStep,
            Value = Config.UiScale, CustomMinimumSize = new Vector2(0, SliderHeight),
        };
        var scaleValue = new Label { Text = Percent(Config.UiScale), CustomMinimumSize = new Vector2(ValueLabelWidth, 0) };
        _uiScale.ValueChanged += v => scaleValue.Text = Percent((float)v);
        var scaleRow = Row("UI Size", _uiScale);
        scaleRow.AddChild(scaleValue);
        scaleRow.TooltipText = "Scales every menu, window and HUD element. Larger values suit small or touch screens.";
        vb.AddChild(scaleRow);

        _nameScale = new HSlider
        {
            MinValue = Config.NamePlateScaleMin, MaxValue = Config.NamePlateScaleMax, Step = Config.NamePlateScaleStep,
            Value = Config.NamePlateScale, CustomMinimumSize = new Vector2(0, SliderHeight),
        };
        var nameScaleValue = new Label
        {
            Text = Percent(Config.NamePlateScale), CustomMinimumSize = new Vector2(ValueLabelWidth, 0),
        };
        _nameScale.ValueChanged += v => nameScaleValue.Text = Percent((float)v);
        var nameScaleRow = Row("Name Size", _nameScale);
        nameScaleRow.AddChild(nameScaleValue);
        nameScaleRow.TooltipText = "Size of the names over characters, monsters and NPCs.";
        vb.AddChild(nameScaleRow);

        vb.AddChild(SliderRow("Name Distance", CrowdSettings.NameplateDistanceMin, CrowdSettings.NameplateDistanceMax,
            DistanceStep, o => o.Crowd.NameplateDistance,
            (o, v) => o with { Crowd = o.Crowd with { NameplateDistance = v } }, Meters,
            "How far away names are still shown above heads."));
        vb.AddChild(ToggleRow("My Name", o => o.Crowd.ShowOwnName,
            (o, v) => o with { Crowd = o.Crowd with { ShowOwnName = v } }));
        vb.AddChild(ToggleRow("Player Names", o => o.Crowd.ShowPlayerNames,
            (o, v) => o with { Crowd = o.Crowd with { ShowPlayerNames = v } }));
        vb.AddChild(ToggleRow("NPC Names", o => o.Crowd.ShowNpcNames,
            (o, v) => o with { Crowd = o.Crowd with { ShowNpcNames = v } }));
        vb.AddChild(ToggleRow("Monster Names", o => o.Crowd.ShowMonsterNames,
            (o, v) => o with { Crowd = o.Crowd with { ShowMonsterNames = v } }));

        var overlayRow = Row("Performance Overlay", _overlay = EnumOption(OverlayChoices, Config.PerfOverlay));
        overlayRow.TooltipText = "Frame Rate shows FPS and ping. Full adds a frame time graph, processor and graphics "
                                 + "card timings, visible players and live effects.";
        vb.AddChild(overlayRow);
    }

    private static OptionButton EnumOption<T>((T Value, string Label)[] choices, T selected) where T : struct, Enum
    {
        var option = new OptionButton();
        foreach (var (value, label) in choices)
            option.AddItem(label, Convert.ToInt32(value));
        option.Selected = option.GetItemIndex(Convert.ToInt32(selected));
        return option;
    }

    private static T Selected<T>(OptionButton option) where T : struct, Enum =>
        (T)Enum.ToObject(typeof(T), option.GetSelectedId());

    private int SelectedMonitor => _monitor.ItemCount > 0 ? _monitor.GetSelectedId() : Config.CurrentMonitor;

    private void FillResolutions(int width, int height)
    {
        int screen = SelectedMonitor >= 0 ? SelectedMonitor : DisplayServer.WindowGetCurrentScreen();
        _resolutions = DisplayModes.For(DisplayServer.ScreenGetSize(screen), new Vector2I(width, height));
        _res.Clear();
        int selected = 0;
        for (int i = 0; i < _resolutions.Length; i++)
        {
            var size = _resolutions[i];
            _res.AddItem(i == 0 ? $"{size.X} x {size.Y} (native)" : $"{size.X} x {size.Y}", i);
            if (size.X == width && size.Y == height) selected = i;
        }
        _res.Selected = selected;
    }

    private void SyncResolutionEnabled() =>
        _res.Disabled = Selected<Config.VideoMode>(_mode) != Config.VideoMode.Windowed;

    private Config.VideoState CollectVideo()
    {
        if (!Platform.PointerUi) return Config.Video;
        var mode = Selected<Config.VideoMode>(_mode);
        var size = mode == Config.VideoMode.Windowed && _resolutions.Length > 0
            ? _resolutions[Mathf.Max(0, _res.Selected)]
            : new Vector2I(Config.WinWidth, Config.WinHeight);
        int monitor = DisplayModes.ChosenMonitor(Config.Monitor, _shownMonitor, SelectedMonitor);
        return new Config.VideoState(mode, monitor, size.X, size.Y, Selected<Config.SyncMode>(_vsync));
    }

    private void ApplyVideo()
    {
        var before = Config.Video;
        var after = CollectVideo();
        if (before == after) return;
        Config.SetVideo(after);
        if (!RevertCountdown.NeedsConfirmation(before, after)) return;
        _revertTo = _countdown.Active ? _revertTo : before;
        _countdown.Start();
        ShowConfirm();
    }

    private void ShowConfirm()
    {
        if (_confirm == null)
        {
            var dim = new ColorRect { Color = new Color(0, 0, 0, ConfirmDimAlpha) };
            dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            var center = new CenterContainer();
            center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            dim.AddChild(center);
            var panel = new PanelContainer();
            center.AddChild(panel);
            var margin = new MarginContainer();
            foreach (var side in new[] { "left", "right", "top", "bottom" })
                margin.AddThemeConstantOverride($"margin_{side}", CountdownMargin);
            panel.AddChild(margin);
            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", CountdownSeparation);
            margin.AddChild(box);
            _confirmText = new Label { HorizontalAlignment = HorizontalAlignment.Center };
            _confirmText.AddThemeFontSizeOverride("font_size", CountdownFontSize);
            box.AddChild(_confirmText);
            var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            buttons.AddThemeConstantOverride("separation", CountdownSeparation);
            box.AddChild(buttons);
            var keep = new Button { Text = "Keep", CustomMinimumSize = ActionButtonSize };
            keep.Pressed += KeepVideo;
            buttons.AddChild(keep);
            var revert = new Button { Text = "Revert", CustomMinimumSize = ActionButtonSize };
            revert.Pressed += RevertVideo;
            buttons.AddChild(revert);
            AddChild(dim);
            _confirm = dim;
        }
        _confirm.Visible = true;
        UpdateConfirmText();
    }

    private void UpdateConfirmText()
    {
        if (_confirmText != null)
            _confirmText.Text = $"Keep these display settings?\nReverting in {_countdown.SecondsLeft} s.";
    }

    private void KeepVideo()
    {
        _countdown.Cancel();
        if (_confirm != null) _confirm.Visible = false;
    }

    private void RevertVideo()
    {
        _countdown.Cancel();
        if (_confirm != null) _confirm.Visible = false;
        Config.SetVideo(_revertTo);
        _mode.Selected = _mode.GetItemIndex((int)_revertTo.Mode);
        _shownMonitor = _revertTo.Monitor >= 0 ? _revertTo.Monitor : DisplayServer.WindowGetCurrentScreen();
        _monitor.Selected = _monitor.GetItemIndex(_shownMonitor);
        _vsync.Selected = _vsync.GetItemIndex((int)_revertTo.Sync);
        FillResolutions(_revertTo.Width, _revertTo.Height);
        SyncResolutionEnabled();
    }

    public override void _Process(double delta)
    {
        ProcessPadCapture();
        if (!_countdown.Active) return;
        if (_countdown.Tick(delta)) RevertVideo();
        else UpdateConfirmText();
    }
}
