using System;
using System.Collections.Generic;

namespace LibreKO;

public sealed class AtlasBatches<T>
{
    private readonly List<T> _pending = new();
    private readonly List<T> _inFlight = new();

    public int Pending => _pending.Count;

    public int InFlight => _inFlight.Count;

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

    public void Settle(Action<T> rendered)
    {
        foreach (var item in _inFlight) rendered(item);
        _inFlight.Clear();
    }

    public bool Launch()
    {
        if (_pending.Count == 0) return false;
        _inFlight.AddRange(_pending);
        _pending.Clear();
        return true;
    }
}
