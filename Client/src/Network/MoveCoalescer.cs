using System;
using System.Collections.Generic;

namespace LibreKO.Network;

public readonly record struct EntityMove(float X, float Z, float Y, float Speed, bool Travelling);

public sealed class MoveCoalescer<TMove>
{
    private record struct Slot(int Id, TMove Move, long Since, bool Live);

    private readonly Dictionary<int, int> _slotOf = new();
    private readonly List<Slot> _slots = new();
    private int _head;

    public bool IsEmpty => _slotOf.Count == 0;

    public void Add(int id, TMove move, long now)
    {
        if (_slotOf.TryGetValue(id, out int index))
        {
            _slots[index] = _slots[index] with { Move = move };
            return;
        }
        _slotOf[id] = _slots.Count;
        _slots.Add(new Slot(id, move, now, true));
    }

    public void Flush(int id, Action<int, TMove> apply)
    {
        if (!_slotOf.Remove(id, out int index)) return;
        var slot = _slots[index];
        _slots[index] = slot with { Live = false };
        Compact();
        apply(id, slot.Move);
    }

    public void FlushAll(Action<int, TMove> apply)
    {
        while (TakeNext(out var slot))
            apply(slot.Id, slot.Move);
    }

    public void Drain(Action<int, TMove> apply, FrameBudget budget)
    {
        int applied = 0;
        while (PeekNext(out var next) && budget.Allows(applied, next.Since))
        {
            TakeNext(out var slot);
            apply(slot.Id, slot.Move);
            applied++;
        }
    }

    public void Clear()
    {
        _slotOf.Clear();
        _slots.Clear();
        _head = 0;
    }

    private bool PeekNext(out Slot slot)
    {
        while (_head < _slots.Count && !_slots[_head].Live) _head++;
        if (_head < _slots.Count)
        {
            slot = _slots[_head];
            return true;
        }
        slot = default;
        return false;
    }

    private bool TakeNext(out Slot slot)
    {
        if (!PeekNext(out slot)) return false;
        _slotOf.Remove(slot.Id);
        _slots[_head++] = slot with { Live = false };
        Compact();
        return true;
    }

    private void Compact()
    {
        if (_slotOf.Count * 2 >= _slots.Count) return;
        int kept = 0;
        for (int i = _head; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (!slot.Live) continue;
            _slots[kept] = slot;
            _slotOf[slot.Id] = kept;
            kept++;
        }
        _slots.RemoveRange(kept, _slots.Count - kept);
        _head = 0;
    }
}
