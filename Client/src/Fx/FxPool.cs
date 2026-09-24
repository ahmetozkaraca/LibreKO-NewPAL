using System.Collections.Generic;

namespace LibreKO;

public sealed class FxPool<TKey, TItem> where TKey : notnull where TItem : class
{
    private readonly Dictionary<TKey, Stack<TItem>> _free = new();
    private readonly Dictionary<TKey, long> _used = new();
    private readonly int _perKey;
    private readonly int _total;
    private long _clock;

    public FxPool(int perKey, int total)
    {
        _perKey = perKey;
        _total = total;
    }

    public int Count { get; private set; }

    public bool TryTake(TKey key, out TItem item)
    {
        _used[key] = ++_clock;
        if (_free.TryGetValue(key, out var stack) && stack.Count > 0)
        {
            item = stack.Pop();
            Count--;
            return true;
        }
        item = null!;
        return false;
    }

    public TItem? Return(TKey key, TItem item)
    {
        _used[key] = ++_clock;
        if (!_free.TryGetValue(key, out var stack)) _free[key] = stack = new Stack<TItem>();
        if (stack.Count >= _perKey) return item;
        stack.Push(item);
        Count++;
        return Count > _total ? EvictLeastRecent() : null;
    }

    public List<TItem> Drain()
    {
        var all = new List<TItem>(Count);
        foreach (var stack in _free.Values)
        {
            all.AddRange(stack);
            stack.Clear();
        }
        Count = 0;
        return all;
    }

    private TItem? EvictLeastRecent()
    {
        Stack<TItem>? oldest = null;
        long best = long.MaxValue;
        foreach (var (key, stack) in _free)
        {
            if (stack.Count == 0 || _used[key] >= best) continue;
            best = _used[key];
            oldest = stack;
        }
        if (oldest == null) return null;
        Count--;
        return oldest.Pop();
    }
}
