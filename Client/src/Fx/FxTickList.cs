using System.Collections.Generic;

namespace LibreKO;

public interface IFxTickSlot
{
    int TickSlot { get; set; }
}

public sealed class FxTickList<T> where T : class, IFxTickSlot
{
    private readonly List<T?> _items = new();
    private int _holes;

    public int Count => _items.Count;

    public T? this[int index] => _items[index];

    public void Add(T item)
    {
        if (item.TickSlot >= 0) return;
        item.TickSlot = _items.Count;
        _items.Add(item);
    }

    public void Remove(T item)
    {
        int slot = item.TickSlot;
        item.TickSlot = -1;
        if (slot < 0 || slot >= _items.Count || _items[slot] != item) return;
        _items[slot] = null;
        _holes++;
    }

    public void Compact()
    {
        if (_holes == 0) return;
        int write = 0;
        for (int read = 0; read < _items.Count; read++)
        {
            if (_items[read] is not { } item) continue;
            item.TickSlot = write;
            _items[write++] = item;
        }
        _items.RemoveRange(write, _items.Count - write);
        _holes = 0;
    }

    public void Clear()
    {
        foreach (var item in _items)
            if (item != null) item.TickSlot = -1;
        _items.Clear();
        _holes = 0;
    }
}
