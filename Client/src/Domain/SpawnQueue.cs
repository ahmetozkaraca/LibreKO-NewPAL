using System;
using System.Collections.Generic;

namespace LibreKO.Domain;

public sealed class SpawnQueue<T>
{
    public const double BaseBudgetMs = 3.5;
    public const double MaxBudgetMs = 8.0;
    public const int BacklogStart = 16;
    public const double BacklogMsPerEntry = 0.1;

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

    public static double BudgetMs(int pending) =>
        Math.Min(MaxBudgetMs, BaseBudgetMs + Math.Max(0, pending - BacklogStart) * BacklogMsPerEntry);

    public int Drain(Func<T, float> distanceSq, Func<int, T, bool> take, Func<double> elapsedMs)
    {
        if (_pending.Count == 0) return 0;
        double budget = BudgetMs(_pending.Count);
        _ranked.Clear();
        foreach (var (id, queued) in _pending) _ranked.Add((id, distanceSq(queued.Item), queued.Order));
        _ranked.Sort(static (a, b) => a.DistanceSq != b.DistanceSq
            ? a.DistanceSq.CompareTo(b.DistanceSq)
            : a.Order.CompareTo(b.Order));

        int taken = 0;
        foreach (var (id, _, _) in _ranked)
        {
            if (elapsedMs() >= budget) break;
            if (!_pending.TryGetValue(id, out var queued) || !take(id, queued.Item)) continue;
            _pending.Remove(id);
            taken++;
        }
        return taken;
    }
}
