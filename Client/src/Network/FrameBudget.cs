using System;

namespace LibreKO.Network;

public readonly struct FrameBudget
{
    private const int MinimumPerFrame = 1;

    private readonly Func<long> _clock;
    private readonly long _deadline;
    private readonly long _maxDeferral;

    public FrameBudget(Func<long> clock, long budget, long maxDeferral)
    {
        _clock = clock;
        _deadline = clock() + budget;
        _maxDeferral = maxDeferral;
    }

    public bool Allows(int doneThisFrame, long since) =>
        doneThisFrame < MinimumPerFrame || _clock() < _deadline || _clock() - since >= _maxDeferral;
}
