using System;
using System.Collections.Generic;

namespace LibreKO.Domain;

public sealed class TopK
{
    private readonly List<int> _pool = new();
    private float[] _keys = Array.Empty<float>();
    private int[] _heap = Array.Empty<int>();
    private int _count;

    public void Reset(int candidates)
    {
        _pool.Clear();
        _count = 0;
        if (_keys.Length < candidates) _keys = new float[Math.Max(candidates, _keys.Length * 2)];
    }

    public void Offer(int index, float key)
    {
        _keys[index] = key;
        _pool.Add(index);
    }

    public int Select(int k, bool[] chosen)
    {
        if (k <= 0) return 0;
        if (_heap.Length < k) _heap = new int[Math.Max(k, _heap.Length * 2)];
        _count = 0;
        foreach (int index in _pool)
        {
            if (_count < k)
            {
                _heap[_count] = index;
                SiftUp(_count++);
            }
            else if (Before(index, _heap[0]))
            {
                _heap[0] = index;
                SiftDown(0);
            }
        }
        for (int i = 0; i < _count; i++) chosen[_heap[i]] = true;
        return _count;
    }

    private bool Before(int a, int b) => _keys[a] < _keys[b] || (_keys[a] == _keys[b] && a < b);

    private void SiftUp(int at)
    {
        while (at > 0)
        {
            int parent = (at - 1) / 2;
            if (!Before(_heap[parent], _heap[at])) return;
            (_heap[parent], _heap[at]) = (_heap[at], _heap[parent]);
            at = parent;
        }
    }

    private void SiftDown(int at)
    {
        while (true)
        {
            int left = 2 * at + 1, right = left + 1, worst = at;
            if (left < _count && Before(_heap[worst], _heap[left])) worst = left;
            if (right < _count && Before(_heap[worst], _heap[right])) worst = right;
            if (worst == at) return;
            (_heap[worst], _heap[at]) = (_heap[at], _heap[worst]);
            at = worst;
        }
    }
}
