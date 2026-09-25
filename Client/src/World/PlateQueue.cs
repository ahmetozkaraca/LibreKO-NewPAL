using System.Collections.Generic;

namespace LibreKO;

public interface IQueuedPlate
{
    int QueuedSerial { get; set; }
}

public sealed class PlateQueue<T> where T : class, IQueuedPlate
{
    private readonly List<T> _items = new();
    private int _serial;

    public int Count => _items.Count;

    public T this[int index] => _items[index];

    public bool Offer(T plate, float alpha)
    {
        if (alpha <= 0f || plate.QueuedSerial == _serial) return false;
        plate.QueuedSerial = _serial;
        _items.Add(plate);
        return true;
    }

    public void EndFrame()
    {
        _items.Clear();
        _serial++;
    }
}
