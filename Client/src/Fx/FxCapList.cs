using System.Collections.Generic;
using Godot;

namespace LibreKO;

public interface IFxCapped
{
    int CapSlot { get; set; }
    Vector3 CapPosition { get; }
    bool CapForced { get; }
    bool CapExcluded { get; }
    void SetCapAllowed(bool allowed);
}

public sealed class FxCapList
{
    private readonly List<IFxCapped> _items = new();
    private float[] _distances = new float[64];
    private bool[] _chosen = new bool[64];

    public int Count => _items.Count;

    public IFxCapped this[int index] => _items[index];

    public void Add(IFxCapped item)
    {
        if (item.CapSlot >= 0) return;
        item.CapSlot = _items.Count;
        _items.Add(item);
    }

    public void Remove(IFxCapped item)
    {
        int slot = item.CapSlot;
        if (slot < 0 || slot >= _items.Count || _items[slot] != item) return;
        var last = _items[^1];
        _items[slot] = last;
        last.CapSlot = slot;
        _items.RemoveAt(_items.Count - 1);
        item.CapSlot = -1;
    }

    public void Clear()
    {
        foreach (var item in _items) item.CapSlot = -1;
        _items.Clear();
    }

    public int Select(Vector3 eye, int limit, float range)
    {
        int n = _items.Count;
        if (_distances.Length < n)
        {
            _distances = new float[n * 2];
            _chosen = new bool[n * 2];
        }
        for (int i = 0; i < n; i++)
        {
            var item = _items[i];
            _distances[i] = item.CapExcluded ? float.PositiveInfinity
                : item.CapForced ? -1f
                : item.CapPosition.DistanceSquaredTo(eye);
        }
        int picked = FxNearest.Select(_distances.AsSpan(0, n), limit, range * range, _chosen.AsSpan(0, n));
        for (int i = 0; i < n; i++) _items[i].SetCapAllowed(_chosen[i]);
        return picked;
    }
}
