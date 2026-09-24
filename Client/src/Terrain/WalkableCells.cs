using System;
using System.Collections;
using Godot;

namespace LibreKO;

public sealed class WalkableCells
{
    public const float FloorMinNormalY = 0.5f;

    private readonly float _cell;
    private readonly int _side;
    private readonly BitArray _bits;

    public WalkableCells(float extent, float cellSize)
    {
        _cell = cellSize;
        _side = Math.Max(1, (int)MathF.Ceiling(extent / cellSize) + 1);
        _bits = new BitArray(_side * _side);
    }

    public void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
    {
        var n = (b - a).Cross(c - a);
        float len = n.Length();
        if (len <= 0f || MathF.Abs(n.Y) < FloorMinNormalY * len) return;
        int x0 = CellOf(MathF.Min(a.X, MathF.Min(b.X, c.X)));
        int x1 = CellOf(MathF.Max(a.X, MathF.Max(b.X, c.X)));
        int z0 = CellOf(MathF.Min(a.Z, MathF.Min(b.Z, c.Z)));
        int z1 = CellOf(MathF.Max(a.Z, MathF.Max(b.Z, c.Z)));
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                _bits[z * _side + x] = true;
    }

    public bool MayHaveFloor(float koX, float koZ)
    {
        int x = (int)MathF.Floor(koX / _cell), z = (int)MathF.Floor(koZ / _cell);
        if (x < 0 || z < 0 || x >= _side || z >= _side) return true;
        return _bits[z * _side + x];
    }

    private int CellOf(float v) => Math.Clamp((int)MathF.Floor(v / _cell), 0, _side - 1);
}
