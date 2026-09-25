using System.Buffers;
using System.Threading.Channels;

namespace LibreKO.Common.Infrastructure.Network;

public sealed class PacketSendQueue
{
    public const int Capacity = 16384;
    public const int MaxSendBatch = 256;
    public const int BatchWindowMs = 10;

    public static readonly TimeSpan BatchWindow = TimeSpan.FromMilliseconds(BatchWindowMs);

    private const int InitialBatchBytes = 16 * 1024;

    private readonly Channel<Packet> _queue = Channel.CreateUnbounded<Packet>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

    private int _count;

    public int Count => Volatile.Read(ref _count);

    public bool TryEnqueue(Packet packet)
    {
        if (Interlocked.Increment(ref _count) > Capacity || !_queue.Writer.TryWrite(packet))
        {
            Interlocked.Decrement(ref _count);
            return false;
        }

        return true;
    }

    public void Complete() => _queue.Writer.TryComplete();

    public async Task DrainAsync(
        TimeSpan batchWindow,
        TimeProvider time,
        Func<bool> closed,
        Action<ArrayBufferWriter<byte>, Packet> append,
        Func<ReadOnlyMemory<byte>, Task<bool>> flush)
    {
        var reader = _queue.Reader;
        var batch = new ArrayBufferWriter<byte>(InitialBatchBytes);
        while (await reader.WaitToReadAsync())
        {
            if (closed())
                return;

            if (batchWindow > TimeSpan.Zero && Count < MaxSendBatch)
            {
                await Task.Delay(batchWindow, time);
                if (closed())
                    return;
            }

            batch.ResetWrittenCount();
            var framed = 0;
            while (framed < MaxSendBatch && reader.TryRead(out var packet))
            {
                Interlocked.Decrement(ref _count);
                append(batch, packet);
                framed++;
            }

            if (batch.WrittenCount > 0 && !await flush(batch.WrittenMemory))
                return;
        }
    }
}
