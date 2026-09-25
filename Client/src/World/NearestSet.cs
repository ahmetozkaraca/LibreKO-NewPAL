using System.Collections.Generic;

namespace LibreKO;

public sealed class NearestSet<T> where T : class
{
    private readonly T?[] _items;
    private readonly float[] _keys;
    private readonly HashSet<T> _chosen = new(ReferenceEqualityComparer.Instance);
    private int _count;
    private int _farthest;

    public NearestSet(int capacity)
    {
        _items = new T?[capacity];
        _keys = new float[capacity];
    }

    public void Offer(T item, float key)
    {
        if (_items.Length == 0) return;
        if (_count < _items.Length)
        {
            _items[_count] = item;
            _keys[_count] = key;
            if (_count == 0 || key > _keys[_farthest]) _farthest = _count;
            _count++;
            return;
        }
        if (key >= _keys[_farthest]) return;
        _items[_farthest] = item;
        _keys[_farthest] = key;
        for (int i = 0; i < _count; i++)
            if (_keys[i] > _keys[_farthest]) _farthest = i;
    }

    public void Commit()
    {
        _chosen.Clear();
        for (int i = 0; i < _count; i++)
        {
            _chosen.Add(_items[i]!);
            _items[i] = null;
        }
        _count = 0;
        _farthest = 0;
    }

    public bool Contains(T item) => _chosen.Contains(item);
}
