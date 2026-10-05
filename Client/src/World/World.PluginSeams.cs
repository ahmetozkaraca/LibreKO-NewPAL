using Godot;
using LibreKO.Plugins;

namespace LibreKO;

public partial class World
{
    private void PluginSeamsInit()
    {
        if (!Platform.TouchUi) PluginHudReplace(ExpBarLayerIndex, HudPart.ExpBar);
        PluginStatusIconsSeam();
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
}
