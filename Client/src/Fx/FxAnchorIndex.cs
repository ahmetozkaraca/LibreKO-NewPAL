using System.Collections.Generic;

namespace LibreKO;

public sealed class FxAnchorIndex<TAnchor, TItem> where TAnchor : class where TItem : class
{
    private readonly Dictionary<TAnchor, List<TItem>> _byAnchor = new(ReferenceEqualityComparer.Instance);
    private readonly Stack<List<TItem>> _spare = new();

    public void Add(TAnchor anchor, TItem item)
    {
        if (!_byAnchor.TryGetValue(anchor, out var items))
            _byAnchor[anchor] = items = _spare.TryPop(out var spare) ? spare : new List<TItem>();
        items.Add(item);
    }

    public void Remove(TAnchor anchor, TItem item)
    {
        if (!_byAnchor.TryGetValue(anchor, out var items)) return;
        int at = items.IndexOf(item);
        if (at < 0) return;
        items[at] = items[^1];
        items.RemoveAt(items.Count - 1);
        if (items.Count > 0) return;
        _byAnchor.Remove(anchor);
        _spare.Push(items);
    }

    public void Take(TAnchor anchor, List<TItem> into)
    {
        if (!_byAnchor.Remove(anchor, out var items)) return;
        into.AddRange(items);
        items.Clear();
        _spare.Push(items);
    }

    public void Clear()
    {
        foreach (var items in _byAnchor.Values)
        {
            items.Clear();
            _spare.Push(items);
        }
        _byAnchor.Clear();
    }
}
