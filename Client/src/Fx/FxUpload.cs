using System;
using System.Buffers;
using System.Collections.Concurrent;
using Godot;

namespace LibreKO;

internal static class FxUpload
{
    private readonly record struct Pending(Rid Buffer, int Offset, int Size, byte[] Bytes);

    private static readonly ConcurrentQueue<Pending> Queue = new();
    private static readonly Callable Drain = Callable.From(DrainOnRenderThread);
    private static bool _queued;

    public static void Send(Rid buffer, byte[] mirror, FxUploadPlan plan)
    {
        if (plan.Empty) return;
        int size = plan.Count * FxBucketRecords.StrideBytes;
        int offset = plan.Whole ? 0 : plan.From * FxBucketRecords.StrideBytes;
        var bytes = ArrayPool<byte>.Shared.Rent(size);
        Buffer.BlockCopy(mirror, offset, bytes, 0, size);
        Queue.Enqueue(new Pending(buffer, offset, size, bytes));
        _queued = true;
    }

    public static void Submit()
    {
        if (!_queued) return;
        _queued = false;
        RenderingServer.CallOnRenderThread(Drain);
    }

    private static void DrainOnRenderThread()
    {
        var device = RenderingServer.GetRenderingDevice();
        while (Queue.TryDequeue(out var pending))
        {
            device?.BufferUpdate(pending.Buffer, (uint)pending.Offset, (uint)pending.Size, pending.Bytes.AsSpan(0, pending.Size));
            ArrayPool<byte>.Shared.Return(pending.Bytes);
        }
    }
}
