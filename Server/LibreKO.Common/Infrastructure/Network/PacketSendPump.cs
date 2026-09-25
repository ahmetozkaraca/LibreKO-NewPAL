using System.Collections.Concurrent;

namespace LibreKO.Common.Infrastructure.Network;

public sealed class PacketSendPump : IDisposable
{
    private readonly ITimer _timer;
    private readonly ConcurrentQueue<PacketSendQueue> _enlisted = new();
    private volatile bool _disposed;

    public PacketSendPump(TimeProvider time, TimeSpan window)
    {
        _timer = time.CreateTimer(_ => Beat(), null, window, window);
    }

    public void Enlist(PacketSendQueue queue)
    {
        _enlisted.Enqueue(queue);
        if (_disposed)
            Beat();
    }

    public void Beat()
    {
        var due = _enlisted.Count;
        for (var released = 0; released < due && _enlisted.TryDequeue(out var queue); released++)
            queue.Release();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
        Beat();
    }
}
