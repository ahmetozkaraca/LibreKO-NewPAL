using System.Collections.Generic;

namespace LibreKO.Domain;

public sealed class DespawnGrace<T>
{
    public const double Seconds = 5.0;

    private readonly Dictionary<int, (T Item, double ExpiresAt)> _parked = new();
    private readonly List<int> _expired = new();

    public int Count => _parked.Count;

    public void Park(int id, T item, double now) => _parked[id] = (item, now + Seconds);

    public void ForEach(System.Action<T> action)
    {
        foreach (var (item, _) in _parked.Values) action(item);
    }

    public bool TryReclaim(int id, out T item)
    {
        if (_parked.Remove(id, out var parked))
        {
            item = parked.Item;
            return true;
        }
        item = default!;
        return false;
    }

    public void TakeExpired(double now, List<T> into, int max)
    {
        _expired.Clear();
        foreach (var (id, parked) in _parked)
        {
            if (_expired.Count >= max) break;
            if (now >= parked.ExpiresAt) _expired.Add(id);
        }
        foreach (int id in _expired)
            if (_parked.Remove(id, out var parked)) into.Add(parked.Item);
    }
}
