using System;
using System.Collections.Generic;

namespace LibreKO.Domain;

public sealed class SpawnQueue<T>
{
    private readonly Dictionary<int, (T Item, long Order)> _pending = new();
    private readonly List<(int Id, float DistanceSq, long Order)> _ranked = new();
    private long _arrivals;

    public int Count => _pending.Count;

    public void Add(int id, T item)
    {
        long order = _pending.TryGetValue(id, out var queued) ? queued.Order : _arrivals++;
        _pending[id] = (item, order);
    }

    public bool Remove(int id) => _pending.Remove(id);

    public int Drain(Func<T, float> distanceSq, Func<int, T, bool> take, Func<double> elapsedMs, double budgetMs)
    {
        if (_pending.Count == 0 || budgetMs <= 0) return 0;
        _ranked.Clear();
        foreach (var (id, queued) in _pending) _ranked.Add((id, distanceSq(queued.Item), queued.Order));
        _ranked.Sort(static (a, b) => a.DistanceSq != b.DistanceSq
            ? a.DistanceSq.CompareTo(b.DistanceSq)
            : a.Order.CompareTo(b.Order));

        int taken = 0;
        foreach (var (id, _, _) in _ranked)
        {
            if (elapsedMs() >= budgetMs) break;
            if (!_pending.TryGetValue(id, out var queued) || !take(id, queued.Item)) continue;
            _pending.Remove(id);
            taken++;
        }
        return taken;
    }
}
