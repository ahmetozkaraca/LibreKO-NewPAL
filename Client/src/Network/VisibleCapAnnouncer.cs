using System;

namespace LibreKO.Network;

public sealed class VisibleCapAnnouncer(Func<long> clock, long minInterval)
{
    private const int NotAnnounced = 0;

    private int _wanted = NotAnnounced;
    private int _announced = NotAnnounced;
    private long _sentAt;

    public void Want(int cap) => _wanted = cap;

    public void Restart()
    {
        _announced = NotAnnounced;
        _sentAt = clock() - minInterval;
    }

    public bool TryTake(out int cap)
    {
        cap = _wanted;
        if (_wanted == NotAnnounced || _wanted == _announced || clock() - _sentAt < minInterval)
            return false;

        _announced = _wanted;
        _sentAt = clock();
        return true;
    }
}
