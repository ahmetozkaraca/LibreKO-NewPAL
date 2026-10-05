namespace LibreKO.Plugins;

internal sealed class PluginPrompt
{
    private readonly Func<DialogRequest, Action> _present;
    private DialogRequest? _request;
    private Action? _close;

    public PluginPrompt(Func<DialogRequest, Action> present) => _present = present;

    public event Action? Changed;

    public void Show(string title, string message, string confirmText, string? cancelText, Action confirm,
        Action cancel)
    {
        Close();
        DialogRequest? request = null;
        request = new DialogRequest(title, message, confirmText, cancelText, true,
            () => Answer(request, confirm), () => Answer(request, cancel), () => Answer(request, cancel));
        _request = request;
        _close = _present(request);
        Changed?.Invoke();
    }

    public void Hide()
    {
        if (_request == null) return;
        Close();
        Changed?.Invoke();
    }

    private void Close()
    {
        var close = _close;
        _request = null;
        _close = null;
        close?.Invoke();
    }

    private void Answer(DialogRequest? request, Action answer)
    {
        if (request == null || request != _request) return;
        Hide();
        answer();
    }
}
