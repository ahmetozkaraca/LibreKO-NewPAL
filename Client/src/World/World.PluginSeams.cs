using Godot;
using LibreKO.Plugins;

namespace LibreKO;

public partial class World
{
    private const string ClanWindowTitle = "Clan";

    private HudWindow? _pluginClanWindow;

    private void PluginSeamsInit()
    {
        if (!Platform.TouchUi) PluginHudReplace(ExpBarLayerIndex, HudPart.ExpBar);
        PluginStatusIconsSeam();
        PluginClanSeam();
    }

    private void PluginStatusIconsSeam()
    {
        if (!PluginHost.Ui.HudHidden(HudPart.StatusIcons)) return;
        foreach (var layer in new[]
                 {
                     _clockLabel.GetParent<CanvasLayer>(), _premiumLayer, _clanPremiumLayer, _mailIconLayer,
                     _attendanceGiftLayer, _trophyLayer,
                 })
            layer.Visible = false;
        PluginHudSeam(_topIconLayer, HudPart.StatusIcons);
    }

    private void PluginClanSeam()
    {
        if (PluginHost.Ui.RuleFor(ClanWindowId) is not { } rule) return;
        if (!PluginHost.Ui.IsWindowOverridden(ClanWindowId))
        {
            foreach (var extend in rule.Extenders) extend(_clanContent);
            return;
        }
        var window = new HudWindow(ClanWindowId, ClanWindowTitle) { Visible = false };
        window.Body.AddChild(_clanContent);
        window.VisibilityChanged += () =>
        {
            if (window.Visible) EnsureClanLoaded();
        };
        _mainLayer.AddChild(window);
        _pluginClanWindow = window;
    }
}
