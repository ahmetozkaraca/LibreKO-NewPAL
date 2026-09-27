using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public sealed class TerrainChunkLod
{
    public required int Step;
    public required float Start;
    public required Vector3[] Positions;
    public required Vector3[] Normals;
    public required Color[]? Colors;
    public required int[] Indices;
}

public sealed class TerrainChunk
{
    public required Aabb Bounds;
    public required TerrainChunkLod[] Lods;
    public required Vector3[] OccluderVertices;
    public required int[] OccluderIndices;
}

public sealed class TerrainMesher
{
    public const int ChunkCells = 32;
    public const int OccluderStep = 4;
    public const float OccluderSink = 1f;
    public const float SkirtPad = 0.5f;
    public const float LodAngularTolerance = 0.002f;

    private static readonly int[] LodSteps = { 1, 2, 4 };
    private static readonly float[] MinLodStart = { 0f, 200f, 400f };
    private static readonly Color LowColor = new(0.36f, 0.50f, 0.30f);
    private static readonly Color HighColor = new(0.62f, 0.60f, 0.55f);

    private readonly float[] _heights;
    private readonly int _n;
    private readonly float _cell;
    private readonly bool _colors;
    private readonly float _minHeight;
    private readonly float _heightSpan;

    public TerrainMesher(float[] heights, int mapSize, float cellSize, bool withColors)
    {
        _heights = heights;
        _n = mapSize;
        _cell = cellSize;
        _colors = withColors;
        float mn = float.MaxValue, mx = float.MinValue;
        foreach (var h in heights) { if (h < mn) mn = h; if (h > mx) mx = h; }
        _minHeight = mn;
        _heightSpan = mx - mn;
    }

    public int ChunksPerSide => (_n - 1 + ChunkCells - 1) / ChunkCells;

    private float H(int x, int z) => _heights[z * _n + x];

    public TerrainChunk? Build(int cx, int cz)
    {
        int x0 = cx * ChunkCells, z0 = cz * ChunkCells;
        int x1 = Math.Min(x0 + ChunkCells, _n - 1), z1 = Math.Min(z0 + ChunkCells, _n - 1);
        if (x1 <= x0 || z1 <= z0) return null;

        float skirt = SkirtDepth(x0, z0, x1, z1);
        var lods = new List<TerrainChunkLod>(LodSteps.Length);
        float previous = -1f;
        for (int level = 0; level < LodSteps.Length; level++)
        {
            int step = LodSteps[level];
            float start = level == 0
                ? 0f
                : MathF.Max(MinLodStart[level],
                    MaxError(x0, z0, x1, z1, step) / LodAngularTolerance + RenderRange.ChunkReach);
            if (level > 0 && (start <= previous || start >= RenderRange.TerrainFull)) continue;
            lods.Add(BuildLod(x0, z0, x1, z1, step, start, skirt));
            previous = start;
        }

        var (occVerts, occIndices) = BuildOccluder(x0, z0, x1, z1);
        return new TerrainChunk
        {
            Bounds = BoundsOf(lods[0].Positions),
            Lods = lods.ToArray(),
            OccluderVertices = occVerts,
            OccluderIndices = occIndices,
        };
    }

    public (Vector3[] Vertices, int[] Indices)? Occluder(int cx, int cz)
    {
        int x0 = cx * ChunkCells, z0 = cz * ChunkCells;
        int x1 = Math.Min(x0 + ChunkCells, _n - 1), z1 = Math.Min(z0 + ChunkCells, _n - 1);
        if (x1 <= x0 || z1 <= z0) return null;
        return BuildOccluder(x0, z0, x1, z1);
    }

    public static int[] Samples(int from, int to, int step)
    {
        int count = (to - from + step - 1) / step + 1;
        var samples = new int[count];
        for (int i = 0; i < count - 1; i++) samples[i] = from + i * step;
        samples[count - 1] = to;
        return samples;
    }

    private Vector3 Position(int x, int z, float lower = 0f) =>
        Coord.ToGodot(x * _cell, H(x, z) - lower, z * _cell);

    private Vector3 GridNormal(int x, int z)
    {
        int xm = Math.Max(x - 1, 0), xp = Math.Min(x + 1, _n - 1);
        int zm = Math.Max(z - 1, 0), zp = Math.Min(z + 1, _n - 1);
        float dhdx = (H(xp, z) - H(xm, z)) / ((xp - xm) * _cell);
        float dhdz = (H(x, zp) - H(x, zm)) / ((zp - zm) * _cell);
        return Coord.DirToGodot(-dhdx, 1f, -dhdz).Normalized();
    }

    private Color Tint(int x, int z)
    {
        float t = _heightSpan > 0f ? Math.Clamp((H(x, z) - _minHeight) / _heightSpan, 0f, 1f) : 0f;
        return LowColor.Lerp(HighColor, t);
    }

    private TerrainChunkLod BuildLod(int x0, int z0, int x1, int z1, int step, float start, float skirt)
    {
        var xs = Samples(x0, x1, step);
        var zs = Samples(z0, z1, step);
        int w = xs.Length, d = zs.Length;
        int gridCount = w * d;
        int skirtCount = 2 * (w + d);
        var positions = new Vector3[gridCount + skirtCount];
        var normals = new Vector3[positions.Length];
        var colors = _colors ? new Color[positions.Length] : null;
        var gx = new int[positions.Length];
        var gz = new int[positions.Length];

        for (int j = 0; j < d; j++)
            for (int i = 0; i < w; i++)
            {
                int v = j * w + i;
                gx[v] = xs[i];
                gz[v] = zs[j];
                positions[v] = Position(xs[i], zs[j]);
            }

        var indices = new List<int>((w - 1) * (d - 1) * 6 + skirtCount * 6);
        for (int j = 0; j < d - 1; j++)
            for (int i = 0; i < w - 1; i++)
            {
                int v00 = j * w + i, v10 = v00 + 1, v01 = v00 + w, v11 = v01 + 1;
                indices.Add(v00); indices.Add(v01); indices.Add(v10);
                indices.Add(v10); indices.Add(v01); indices.Add(v11);
            }

        int next = gridCount;
        next = AddSkirt(positions, gx, gz, indices, next, EdgeRow(w, 0), Coord.DirToGodot(0f, 0f, -1f), skirt);
        next = AddSkirt(positions, gx, gz, indices, next, EdgeRow(w, d - 1), Coord.DirToGodot(0f, 0f, 1f), skirt);
        next = AddSkirt(positions, gx, gz, indices, next, EdgeColumn(w, d, 0), Coord.DirToGodot(-1f, 0f, 0f), skirt);
        AddSkirt(positions, gx, gz, indices, next, EdgeColumn(w, d, w - 1), Coord.DirToGodot(1f, 0f, 0f), skirt);

        for (int v = 0; v < positions.Length; v++)
        {
            normals[v] = GridNormal(gx[v], gz[v]);
            if (colors != null) colors[v] = Tint(gx[v], gz[v]);
        }

        return new TerrainChunkLod
        {
            Step = step,
            Start = start,
            Positions = positions,
            Normals = normals,
            Colors = colors,
            Indices = indices.ToArray(),
        };
    }

    private static int[] EdgeRow(int w, int j)
    {
        var edge = new int[w];
        for (int i = 0; i < w; i++) edge[i] = j * w + i;
        return edge;
    }

    private static int[] EdgeColumn(int w, int d, int i)
    {
        var edge = new int[d];
        for (int j = 0; j < d; j++) edge[j] = j * w + i;
        return edge;
    }

    private int AddSkirt(Vector3[] positions, int[] gx, int[] gz, List<int> indices, int next, int[] edge,
                         Vector3 outward, float depth)
    {
        int first = next;
        foreach (int v in edge)
        {
            positions[next] = Position(gx[v], gz[v], depth);
            gx[next] = gx[v];
            gz[next] = gz[v];
            next++;
        }
        for (int k = 0; k < edge.Length - 1; k++)
        {
            int a = edge[k], b = edge[k + 1], la = first + k, lb = first + k + 1;
            AddFacing(positions, indices, a, b, la, outward);
            AddFacing(positions, indices, b, lb, la, outward);
        }
        return next;
    }

    public static Vector3 FrontNormal(Vector3 a, Vector3 b, Vector3 c) => (c - a).Cross(b - a);

    private static void AddFacing(Vector3[] positions, List<int> indices, int a, int b, int c, Vector3 outward)
    {
        indices.Add(a);
        if (FrontNormal(positions[a], positions[b], positions[c]).Dot(outward) >= 0f)
        {
            indices.Add(b); indices.Add(c);
        }
        else
        {
            indices.Add(c); indices.Add(b);
        }
    }

    private float SkirtDepth(int x0, int z0, int x1, int z1)
    {
        int step = LodSteps[^1];
        float error = 0f;
        error = MathF.Max(error, EdgeError(x0, z0, x1, z0, step));
        error = MathF.Max(error, EdgeError(x0, z1, x1, z1, step));
        error = MathF.Max(error, EdgeError(x0, z0, x0, z1, step));
        error = MathF.Max(error, EdgeError(x1, z0, x1, z1, step));
        return error + SkirtPad;
    }

    private float EdgeError(int xa, int za, int xb, int zb, int step)
    {
        bool alongX = za == zb;
        int from = alongX ? xa : za, to = alongX ? xb : zb;
        var samples = Samples(from, to, step);
        float error = 0f;
        for (int s = 0; s < samples.Length - 1; s++)
        {
            int p = samples[s], q = samples[s + 1];
            float hp = alongX ? H(p, za) : H(xa, p);
            float hq = alongX ? H(q, za) : H(xa, q);
            for (int t = p + 1; t < q; t++)
            {
                float h = alongX ? H(t, za) : H(xa, t);
                float line = hp + (hq - hp) * (t - p) / (q - p);
                error = MathF.Max(error, MathF.Abs(h - line));
            }
        }
        return error;
    }

    public float MaxError(int x0, int z0, int x1, int z1, int step)
    {
        var xs = Samples(x0, x1, step);
        var zs = Samples(z0, z1, step);
        float error = 0f;
        for (int j = 0; j < zs.Length - 1; j++)
            for (int i = 0; i < xs.Length - 1; i++)
            {
                int ax = xs[i], bx = xs[i + 1], az = zs[j], bz = zs[j + 1];
                float h00 = H(ax, az), h10 = H(bx, az), h01 = H(ax, bz), h11 = H(bx, bz);
                for (int z = az; z <= bz; z++)
                    for (int x = ax; x <= bx; x++)
                    {
                        float fx = (float)(x - ax) / (bx - ax), fz = (float)(z - az) / (bz - az);
                        float surface = fx + fz <= 1f
                            ? h00 + fx * (h10 - h00) + fz * (h01 - h00)
                            : h11 + (1f - fx) * (h01 - h11) + (1f - fz) * (h10 - h11);
                        error = MathF.Max(error, MathF.Abs(H(x, z) - surface));
                    }
            }
        return error;
    }

    private (Vector3[] Vertices, int[] Indices) BuildOccluder(int x0, int z0, int x1, int z1)
    {
        var xs = Samples(x0, x1, OccluderStep);
        var zs = Samples(z0, z1, OccluderStep);
        int w = xs.Length, d = zs.Length;
        var vertices = new Vector3[w * d];
        for (int j = 0; j < d; j++)
            for (int i = 0; i < w; i++)
            {
                int x = xs[i], z = zs[j];
                float low = float.MaxValue;
                for (int zz = Math.Max(z - OccluderStep, 0); zz <= Math.Min(z + OccluderStep, _n - 1); zz++)
                    for (int xx = Math.Max(x - OccluderStep, 0); xx <= Math.Min(x + OccluderStep, _n - 1); xx++)
                        low = MathF.Min(low, H(xx, zz));
                vertices[j * w + i] = Coord.ToGodot(x * _cell, low - OccluderSink, z * _cell);
            }

        var indices = new int[(w - 1) * (d - 1) * 6];
        int k = 0;
        for (int j = 0; j < d - 1; j++)
            for (int i = 0; i < w - 1; i++)
            {
                int v00 = j * w + i, v10 = v00 + 1, v01 = v00 + w, v11 = v01 + 1;
                indices[k++] = v00; indices[k++] = v01; indices[k++] = v10;
                indices[k++] = v10; indices[k++] = v01; indices[k++] = v11;
            }
        return (vertices, indices);
    }

    private static Aabb BoundsOf(Vector3[] points)
    {
        var min = points[0];
        var max = points[0];
        foreach (var p in points)
        {
            min = new Vector3(MathF.Min(min.X, p.X), MathF.Min(min.Y, p.Y), MathF.Min(min.Z, p.Z));
            max = new Vector3(MathF.Max(max.X, p.X), MathF.Max(max.Y, p.Y), MathF.Max(max.Z, p.Z));
        }
        return new Aabb(min, max - min);
    }
}
