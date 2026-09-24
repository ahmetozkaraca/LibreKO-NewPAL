using System;
using Godot;

namespace LibreKO;

public sealed class DiscBatch
{
    public const int Segments = 24;
    private const int TriangleCorners = 3;
    private const int PointsPerDisc = Segments + 1;
    private const int IndicesPerDisc = Segments * TriangleCorners;

    private static readonly Vector2[] Rim = BuildRim();

    private Vector2[] _points = Array.Empty<Vector2>();
    private Color[] _colors = Array.Empty<Color>();
    private int[] _indices = Array.Empty<int>();
    private Vector2[] _drawPoints = Array.Empty<Vector2>();
    private Color[] _drawColors = Array.Empty<Color>();
    private int[] _drawIndices = Array.Empty<int>();

    public int Discs { get; private set; }

    public Vector2[] Points => Exact(ref _drawPoints, _points, Discs * PointsPerDisc);
    public Color[] Colors => Exact(ref _drawColors, _colors, Discs * PointsPerDisc);
    public int[] Indices => Exact(ref _drawIndices, _indices, Discs * IndicesPerDisc);
    public int Triangles => Discs * Segments;

    public void Clear() => Discs = 0;

    public void Add(Vector2 center, float radius, Color color)
    {
        Reserve(Discs + 1);
        int hub = Discs * PointsPerDisc;
        int index = Discs * IndicesPerDisc;
        _points[hub] = center;
        _colors[hub] = color;
        for (int i = 0; i < Segments; i++)
        {
            _points[hub + 1 + i] = center + Rim[i] * radius;
            _colors[hub + 1 + i] = color;
            _indices[index++] = hub;
            _indices[index++] = hub + 1 + i;
            _indices[index++] = hub + 1 + (i + 1) % Segments;
        }
        Discs++;
    }

    private void Reserve(int discs)
    {
        if (discs * PointsPerDisc <= _points.Length) return;
        int capacity = Math.Max(discs, Discs * 2);
        Array.Resize(ref _points, capacity * PointsPerDisc);
        Array.Resize(ref _colors, capacity * PointsPerDisc);
        Array.Resize(ref _indices, capacity * IndicesPerDisc);
    }

    private static T[] Exact<T>(ref T[] draw, T[] source, int length)
    {
        if (draw.Length != length) draw = new T[length];
        Array.Copy(source, draw, length);
        return draw;
    }

    private static Vector2[] BuildRim()
    {
        var rim = new Vector2[Segments];
        for (int i = 0; i < Segments; i++)
        {
            float angle = Mathf.Tau * i / Segments;
            rim[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return rim;
    }
}
