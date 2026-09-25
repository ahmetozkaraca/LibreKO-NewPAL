using System;
using Godot;

namespace LibreKO;

public sealed class PlateBuffer
{
    public const int TransformFloats = 12;
    public const int ColorFloats = 4;
    public const int CustomFloats = 4;
    public const int Stride = TransformFloats + ColorFloats + CustomFloats;
    public const int InitialCapacity = 128;

    private float[] _data = new float[InitialCapacity * Stride];

    public int Count { get; private set; }
    public int Capacity => _data.Length / Stride;
    public ReadOnlySpan<float> Data => _data;

    public ReadOnlySpan<float> Instances(int capacity) => _data.AsSpan(0, capacity * Stride);

    public void Clear() => Count = 0;

    public void AddText(int slot, Vector2 sizePx, Vector2 offsetPx, Rect2 uv, Color tint)
    {
        if (Count == Capacity) Array.Resize(ref _data, _data.Length * 2);
        var d = _data.AsSpan(Count * Stride, Stride);
        d.Clear();
        d[0] = sizePx.X; d[1] = offsetPx.X; d[2] = uv.Position.X;
        d[4] = sizePx.Y; d[5] = offsetPx.Y; d[6] = uv.Position.Y;
        d[12] = tint.R; d[13] = tint.G; d[14] = tint.B; d[15] = tint.A;
        d[16] = uv.Size.X; d[17] = uv.Size.Y; d[18] = slot;
        Count++;
    }
}
