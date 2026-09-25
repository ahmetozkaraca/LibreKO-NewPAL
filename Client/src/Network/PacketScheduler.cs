using System;
using System.Collections.Generic;

namespace LibreKO.Network;

public enum PacketLane : byte
{
    World,
    Priority,
    Barrier,
}

public sealed class PacketScheduler<T>
{
    private readonly record struct Entry(T Item, long Sequence, long ArrivedAt);

    private readonly Queue<Entry> _priority = new();
    private readonly Queue<Entry> _world = new();
    private readonly Queue<long> _barriers = new();
    private long _sequence;

    public void Enqueue(T item, PacketLane lane, long now)
    {
        var entry = new Entry(item, _sequence++, now);
        if (lane == PacketLane.Priority)
        {
            _priority.Enqueue(entry);
            return;
        }
        if (lane == PacketLane.Barrier) _barriers.Enqueue(entry.Sequence);
        _world.Enqueue(entry);
    }

    public void Drain(Action<T> handle, FrameBudget budget, Func<T, FrameBudget, bool>? ready = null)
    {
        while (_barriers.TryPeek(out long barrier))
        {
            DrainPriority(handle, barrier);
            while (_world.TryPeek(out var head) && head.Sequence <= barrier)
                handle(_world.Dequeue().Item);
            _barriers.TryDequeue(out _);
        }
        DrainPriority(handle, long.MaxValue);

        int handled = 0;
        while (_world.TryPeek(out var head) && budget.Allows(handled, head.ArrivedAt))
        {
            if (ready != null && !ready(head.Item, budget)) return;
            handle(_world.Dequeue().Item);
            handled++;
        }
    }

    public void Clear(Action<T> discard)
    {
        while (_priority.TryDequeue(out var entry)) discard(entry.Item);
        while (_world.TryDequeue(out var entry)) discard(entry.Item);
        _barriers.Clear();
    }

    private void DrainPriority(Action<T> handle, long before)
    {
        while (_priority.TryPeek(out var head) && head.Sequence < before)
            handle(_priority.Dequeue().Item);
    }
}
