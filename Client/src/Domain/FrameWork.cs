using System;

namespace LibreKO.Domain;

public sealed class FrameWork
{
    public const double ShareOfFrame = 0.3;
    public const double MinMs = 1.0;
    public const double MaxMs = 8.0;
    public const int BacklogStart = 16;
    public const double BacklogMsPerEntry = 0.1;

    private double _frameMs = ResolutionGovernor.FrameMs(0, 0, vsync: false);
    private double _budget;
    private double _spent;

    public double FrameMs => _frameMs;

    public void Retarget(double frameMs) => _frameMs = frameMs > 0 ? frameMs : _frameMs;

    public void BeginFrame(int backlog)
    {
        _budget = BudgetMs(_frameMs, backlog);
        _spent = 0;
    }

    public double Remaining => Math.Max(0, _budget - _spent);

    public void Spend(double ms) => _spent += Math.Max(0, ms);

    public static double BudgetMs(double frameMs, int backlog) =>
        Math.Clamp(frameMs * ShareOfFrame + Math.Max(0, backlog - BacklogStart) * BacklogMsPerEntry, MinMs, MaxMs);
}
