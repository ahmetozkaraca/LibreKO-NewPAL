using Godot;

namespace LibreKO;

public partial class DynamicResolution : Node
{
    private const double MsPerSecond = 1000.0;

    private readonly ResolutionGovernor _governor = new();
    private Rid _viewport;
    private double _budgetMs;
    private bool _measuring;

    public override void _Ready()
    {
        _viewport = GetViewport().GetViewportRid();
        Config.GraphicsChanged += Rebase;
        Rebase();
    }

    public override void _ExitTree()
    {
        Config.GraphicsChanged -= Rebase;
        Measure(false);
        Config.ApplyGraphicsToViewport();
    }

    private static double Now => Time.GetTicksMsec() / MsPerSecond;

    private void Measure(bool on)
    {
        if (_measuring == on) return;
        _measuring = on;
        if (on) RenderTiming.Acquire(_viewport);
        else RenderTiming.Release(_viewport);
    }

    private void Rebase()
    {
        Measure(Config.DynamicResolution);
        _governor.Reset(Config.RenderScale, Now);
        _budgetMs = ResolutionGovernor.BudgetMs(
            Config.FpsValue(Config.FpsLimit),
            DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen()),
            Config.VSync);
    }

    public override void _Process(double delta)
    {
        if (!_measuring) return;
        double gpuMs = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
        if (_governor.Sample(gpuMs, _budgetMs, Now))
            GetViewport().Scaling3DScale = _governor.Scale;
    }
}

public static class RenderTiming
{
    private static int _users;

    public static void Acquire(Rid viewport)
    {
        if (_users++ == 0) RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
    }

    public static void Release(Rid viewport)
    {
        if (_users == 0) return;
        if (--_users == 0) RenderingServer.ViewportSetMeasureRenderTime(viewport, false);
    }
}
