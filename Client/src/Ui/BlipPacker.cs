using System;
using Godot;

namespace LibreKO;

public sealed class BlipPacker
{
    public const int TransformFloats = 8;
    public const int ColorFloats = 4;
    public const int CustomFloats = 4;
    public const int FloatsPerBlip = TransformFloats + ColorFloats + CustomFloats;
    public const int InitialCapacity = 256;
    private const float EdgePx = 1f;

    private float[] _buffer = new float[InitialCapacity * FloatsPerBlip];

    public int Count { get; private set; }
    public int Capacity => _buffer.Length / FloatsPerBlip;
    public ReadOnlySpan<float> Buffer => _buffer;
    public ReadOnlySpan<float> Used => _buffer.AsSpan(0, Count * FloatsPerBlip);

    public void Clear() => Count = 0;

    public void AddDisc(Vector2 center, float radius, Color color, float outline) =>
        Add(center, radius, color, outline, 0f);

    public void AddRing(Vector2 center, float radius, Color color, float width) =>
        Add(center, radius, color, 0f, width);

    private void Add(Vector2 center, float radius, Color color, float outline, float ring)
    {
        if (Count == Capacity) Array.Resize(ref _buffer, _buffer.Length * 2);
        float extent = radius + Mathf.Max(outline, ring * 0.5f) + EdgePx;
        float size = extent * 2f;
        int o = Count * FloatsPerBlip;
        var b = _buffer;
        b[o] = size; b[o + 1] = 0f; b[o + 2] = 0f; b[o + 3] = center.X;
        b[o + 4] = 0f; b[o + 5] = size; b[o + 6] = 0f; b[o + 7] = center.Y;
        b[o + 8] = color.R; b[o + 9] = color.G; b[o + 10] = color.B; b[o + 11] = color.A;
        b[o + 12] = radius; b[o + 13] = outline; b[o + 14] = ring; b[o + 15] = extent;
        Count++;
    }
}
