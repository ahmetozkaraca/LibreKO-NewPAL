using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal static class FxUpload
{
    private static readonly Dictionary<int, byte[]> Scratch = new();

    public static void Send(RenderingDevice device, Rid buffer, byte[] mirror, FxUploadPlan plan)
    {
        if (plan.Empty) return;
        int size = plan.Count * FxBucketRecords.StrideBytes;
        if (plan.Whole)
        {
            device.BufferUpdate(buffer, 0, (uint)size, mirror);
            return;
        }
        if (!Scratch.TryGetValue(size, out var bytes)) Scratch[size] = bytes = new byte[size];
        int offset = plan.From * FxBucketRecords.StrideBytes;
        Buffer.BlockCopy(mirror, offset, bytes, 0, size);
        device.BufferUpdate(buffer, (uint)offset, (uint)size, bytes);
    }
}
