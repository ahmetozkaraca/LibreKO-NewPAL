using System.Collections.Generic;

namespace LibreKO;

public sealed class FxFrameCache<TKey, TValue> where TKey : notnull
{
    private readonly Dictionary<TKey, TValue> _values;
    private bool _open;

    public FxFrameCache(IEqualityComparer<TKey> comparer) => _values = new Dictionary<TKey, TValue>(comparer);

    public void Begin()
    {
        _values.Clear();
        _open = true;
    }

    public void End()
    {
        _values.Clear();
        _open = false;
    }

    public void Clear() => _values.Clear();

    public bool TryGet(TKey key, out TValue value)
    {
        if (_open) return _values.TryGetValue(key, out value!);
        value = default!;
        return false;
    }

    public void Store(TKey key, TValue value)
    {
        if (_open) _values[key] = value;
    }
}
