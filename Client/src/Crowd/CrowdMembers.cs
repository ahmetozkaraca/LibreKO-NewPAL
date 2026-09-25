using System;
using System.Collections.Generic;

namespace LibreKO.Crowd;

public sealed class CrowdMembers
{
    public const int MinCapacity = 16;

    private readonly Dictionary<int, int> _index = new();
    private uint[] _packed = new uint[MinCapacity * 2];

    public int Count { get; private set; }
    public bool Dirty { get; set; }
    public int Capacity => _packed.Length / 2;
    public ReadOnlySpan<uint> Packed => _packed.AsSpan(0, Count * 2);

    public bool Contains(int slot) => _index.ContainsKey(slot);

    public void Set(int slot, uint param)
    {
        if (!_index.TryGetValue(slot, out int at))
        {
            at = Count++;
            if (at * 2 >= _packed.Length) Array.Resize(ref _packed, _packed.Length * 2);
            _index[slot] = at;
            _packed[at * 2] = (uint)slot;
        }
        else if (_packed[at * 2 + 1] == param) return;
        _packed[at * 2 + 1] = param;
        Dirty = true;
    }

    public bool Remove(int slot)
    {
        if (!_index.Remove(slot, out int at)) return false;
        int last = --Count;
        if (at != last)
        {
            int moved = (int)_packed[last * 2];
            _packed[at * 2] = _packed[last * 2];
            _packed[at * 2 + 1] = _packed[last * 2 + 1];
            _index[moved] = at;
        }
        Dirty = true;
        return true;
    }
}

public sealed class SlotPool
{
    private readonly Stack<int> _free = new();

    public int HighWater { get; private set; }
    public int InUse => HighWater - _free.Count;

    public int Take() => _free.Count > 0 ? _free.Pop() : HighWater++;

    public void Release(int slot)
    {
        if (slot < 0 || slot >= HighWater) throw new ArgumentOutOfRangeException(nameof(slot));
        _free.Push(slot);
    }
}
