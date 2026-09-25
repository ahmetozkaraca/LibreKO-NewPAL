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

    public void AddText(Vector3 anchor, Vector2 sizePx, Vector2 offsetPx, Rect2 uv, Color tint) =>
        Add(anchor, sizePx, offsetPx, uv.Position, tint, new Color(uv.Size.X, uv.Size.Y, 0f, 0f));

    public void AddBar(Vector3 anchor, Vector2 size, float fill, float alpha) =>
        Add(anchor, size, Vector2.Zero, Vector2.Zero, new Color(1f, 1f, 1f, alpha), new Color(fill, 0f, 0f, 0f));

    private void Add(Vector3 origin, Vector2 column0, Vector2 column1, Vector2 column2, Color color, Color custom)
    {
        if (Count == Capacity) Array.Resize(ref _data, _data.Length * 2);
        var d = _data;
        int o = Count * Stride;
        d[o] = column0.X; d[o + 1] = column1.X; d[o + 2] = column2.X; d[o + 3] = origin.X;
        d[o + 4] = column0.Y; d[o + 5] = column1.Y; d[o + 6] = column2.Y; d[o + 7] = origin.Y;
        d[o + 8] = 0f; d[o + 9] = 0f; d[o + 10] = 0f; d[o + 11] = origin.Z;
        d[o + 12] = color.R; d[o + 13] = color.G; d[o + 14] = color.B; d[o + 15] = color.A;
        d[o + 16] = custom.R; d[o + 17] = custom.G; d[o + 18] = custom.B; d[o + 19] = custom.A;
        Count++;
    }
}
