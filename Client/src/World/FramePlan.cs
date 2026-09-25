using System;
using System.Collections.Generic;

namespace LibreKO;

public enum FramePhase
{
    Input,
    Motor,
    Camera,
    Entities,
    Screen,
}

public sealed class FramePlan
{
    private readonly List<(FramePhase Phase, Action Step)> _pending = new();
    private Action[] _steps = Array.Empty<Action>();

    public FramePlan Add(FramePhase phase, Action step)
    {
        _pending.Add((phase, step));
        return this;
    }

    public void Seal()
    {
        var ordered = new List<Action>(_pending.Count);
        foreach (FramePhase phase in Enum.GetValues<FramePhase>())
            foreach (var (stepPhase, step) in _pending)
                if (stepPhase == phase) ordered.Add(step);
        _steps = ordered.ToArray();
        _pending.Clear();
    }

    public void Run()
    {
        foreach (var step in _steps) step();
    }
}
