using System.Buffers;
using System.Collections.Concurrent;
using System.Threading.Tasks.Sources;

namespace LibreKO.Common.Infrastructure.Network;

public sealed class PacketSendQueue : IValueTaskSource<bool>
{
    public const int Capacity = 16384;
    public const int MaxSendBatch = 256;
    public const int BatchWindowMs = 10;

    public static readonly TimeSpan BatchWindow = TimeSpan.FromMilliseconds(BatchWindowMs);

    private const int InitialBatchBytes = 16 * 1024;
    private const int Running = 0;
    private const int Parked = 1;

    private readonly ConcurrentQueue<Packet> _items = new();
    private ManualResetValueTaskSourceCore<bool> _wake = new() { RunContinuationsAsynchronously = true };
    private int _count;
    private int _state;
    private volatile bool _completed;

    public int Count => Volatile.Read(ref _count);

    public bool IsCompleted => _completed;

    public bool TryEnqueue(Packet packet)
    {
        if (_completed || Interlocked.Increment(ref _count) > Capacity)
        {
            if (!_completed)
                Interlocked.Decrement(ref _count);
            return false;
        }

        _items.Enqueue(packet);
        Wake();
        return true;
    }

    public void Complete()
    {
        _completed = true;
        Wake();
    }

    public async Task DrainAsync(
        PacketSendPump? pump,
        Func<bool> closed,
        Action<ArrayBufferWriter<byte>, Packet> append,
        Func<ReadOnlyMemory<byte>, ValueTask<bool>> flush)
    {
        var batch = new ArrayBufferWriter<byte>(InitialBatchBytes);
        while (true)
        {
            if (_items.IsEmpty && !_completed)
                await Park(pump: null);

            if (_completed || closed())
                return;

            if (pump != null && Count < MaxSendBatch)
            {
                await Park(pump);
                if (closed())
                    return;
            }

            batch.ResetWrittenCount();
            var framed = 0;
            while (framed < MaxSendBatch && _items.TryDequeue(out var packet))
            {
                Interlocked.Decrement(ref _count);
                append(batch, packet);
                framed++;
            }

            if (batch.WrittenCount > 0 && !await flush(batch.WrittenMemory))
                return;
        }
    }

    internal void Release() => _wake.SetResult(true);

    private ValueTask<bool> Park(PacketSendPump? pump)
    {
        _wake.Reset();
        if (pump != null)
        {
            pump.Enlist(this);
            return new ValueTask<bool>(this, _wake.Version);
        }

        Volatile.Write(ref _state, Parked);
        if ((!_items.IsEmpty || _completed) && Interlocked.Exchange(ref _state, Running) == Parked)
            return ValueTask.FromResult(true);

        return new ValueTask<bool>(this, _wake.Version);
    }

    private void Wake()
    {
        if (Volatile.Read(ref _state) == Parked && Interlocked.Exchange(ref _state, Running) == Parked)
            _wake.SetResult(true);
    }

    bool IValueTaskSource<bool>.GetResult(short token) => _wake.GetResult(token);

    ValueTaskSourceStatus IValueTaskSource<bool>.GetStatus(short token) => _wake.GetStatus(token);

    void IValueTaskSource<bool>.OnCompleted(
        Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags) =>
        _wake.OnCompleted(continuation, state, token, flags);
}
