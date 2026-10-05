using Godot;
using LibreKO.Plugins;

namespace LibreKO;

public partial class World
{
    private const string ClanWindowTitle = "Clan";
    private const string TradeWaitTitle = "Trade request";
    private const string TradeWaitCancelText = "Cancel";

    private HudWindow? _pluginClanWindow;
    private PluginPrompt? _pluginTradeWait;

    private void PluginSeamsInit()
    {
        if (!Platform.TouchUi) PluginHudReplace(ExpBarLayerIndex, HudPart.ExpBar);
        PluginStatusIconsSeam();
        PluginClanSeam();
        _pluginTradeWait = new PluginPrompt(request => AskDialog.Present(this, request));
    }

    private bool PluginTradeWaitShow(string text)
    {
        if (_pluginTradeWait == null || PluginHost.Ui.DialogBuilder == null) return false;
        _pluginTradeWait.Show(TradeWaitTitle, text, TradeWaitCancelText, null, CancelExchangeRequest,
            CancelExchangeRequest);
        return true;
    }

    private void PluginTradeWaitHide() => _pluginTradeWait?.Hide();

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
