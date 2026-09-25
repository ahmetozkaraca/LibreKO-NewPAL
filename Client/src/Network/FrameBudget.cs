using System;

namespace LibreKO.Network;

public readonly struct FrameBudget
{
    public const double MaxCatchUp = 4.0;

    private const int MinimumPerFrame = 1;

    private readonly Func<long> _clock;
    private readonly long _start;
    private readonly long _budget;
    private readonly long _catchUpAge;

    public FrameBudget(Func<long> clock, long budget, long catchUpAge)
    {
        _clock = clock;
        _start = clock();
        _budget = budget;
        _catchUpAge = catchUpAge;
    }

    public bool Allows(int doneThisFrame, long since)
    {
        if (doneThisFrame < MinimumPerFrame) return true;
        long now = _clock();
        double catchUp = Math.Min(MaxCatchUp, 1.0 + Math.Max(0, now - since) / (double)_catchUpAge);
        return now - _start < (long)(_budget * catchUp);
    }
}
