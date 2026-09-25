using System;
using System.Collections.Generic;

namespace LibreKO;

public sealed class AtlasBatches<T>
{
    // With threaded rendering a draw already running at launch can finish before the queued update.
    public const int DrawsToSettle = 2;

    private readonly List<T> _pending = new();
    private readonly List<T> _inFlight = new();
    private long _launchedAt;

    public void Queue(T item) => _pending.Add(item);

    public void Forget(T item)
    {
        _pending.Remove(item);
        _inFlight.Remove(item);
    }

    public void Clear()
    {
        _pending.Clear();
        _inFlight.Clear();
    }

    public void Settle(long drawn, Action<T> rendered)
    {
        if (drawn - _launchedAt < DrawsToSettle) return;
        foreach (var item in _inFlight) rendered(item);
        _inFlight.Clear();
    }

    public bool Launch(long drawn)
    {
        if (_pending.Count == 0 || _inFlight.Count > 0) return false;
        _inFlight.AddRange(_pending);
        _pending.Clear();
        _launchedAt = drawn;
        return true;
    }
}
