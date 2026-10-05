using Godot;
using LibreKO.Plugins;

namespace LibreKO;

public sealed class AskDialog
{
    private const int PluginDialogLayer = 220;

    private readonly ConfirmationDialog _native;
    private readonly PluginPrompt _plugin;
    private readonly System.Action _confirm;
    private readonly System.Action _cancel;

    public event System.Action? Changed;

    public AskDialog(Node host, ConfirmationDialog native, System.Action confirm, System.Action cancel)
    {
        _native = native;
        _confirm = confirm;
        _cancel = cancel;
        _plugin = new PluginPrompt(request => Present(host, request));
        native.Confirmed += confirm;
        native.Canceled += cancel;
        native.VisibilityChanged += () => Changed?.Invoke();
        _plugin.Changed += () => Changed?.Invoke();
    }

    public void Popup(string message)
    {
        if (PluginHost.Ui.DialogBuilder == null)
        {
            _native.DialogText = message;
            _native.PopupCentered();
            return;
        }
        _plugin.Show(_native.Title, message, _native.OkButtonText, _native.GetCancelButton().Text, _confirm, _cancel);
    }

    public void Hide()
    {
        _native.Hide();
        _plugin.Hide();
    }

    internal static System.Action Present(Node host, DialogRequest request)
    {
        var layer = new CanvasLayer { Layer = PluginDialogLayer };
        host.AddChild(layer);
        if (PluginHost.Ui.DialogBuilder is { } build) layer.AddChild(build(request));
        return () =>
        {
            if (GodotObject.IsInstanceValid(layer)) layer.QueueFree();
        };
    }
}
