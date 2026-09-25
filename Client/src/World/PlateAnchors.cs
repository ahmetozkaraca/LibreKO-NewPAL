using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace LibreKO;

public sealed class PlateAnchors
{
    public const int Floats = 4;
    public const int RowSlots = 256;
    private const int SlotBytes = Floats * sizeof(float);

    private readonly Stack<int> _free = new();
    private byte[] _bytes = new byte[RowSlots * SlotBytes];

    public int Used { get; private set; }
    public int Capacity => _bytes.Length / SlotBytes;
    public int Rows => Capacity / RowSlots;
    public byte[] Bytes => _bytes;
    public ReadOnlySpan<float> Values => MemoryMarshal.Cast<byte, float>(_bytes);

    public int Allocate()
    {
        if (_free.Count > 0) return _free.Pop();
        if (Used == Capacity) Array.Resize(ref _bytes, _bytes.Length * 2);
        return Used++;
    }

    public void Free(int slot)
    {
        Slot(slot).Clear();
        _free.Push(slot);
    }

    public void Drive(int slot, Vector3 anchor, float alpha)
    {
        if (slot < 0 || alpha <= 0f) return;
        var values = Slot(slot);
        values[0] = anchor.X;
        values[1] = anchor.Y;
        values[2] = anchor.Z;
        values[3] = alpha;
    }

    public void EndFrame() => Array.Clear(_bytes, 0, Used * SlotBytes);

    private Span<float> Slot(int slot) => MemoryMarshal.Cast<byte, float>(_bytes.AsSpan(slot * SlotBytes, SlotBytes));
}
