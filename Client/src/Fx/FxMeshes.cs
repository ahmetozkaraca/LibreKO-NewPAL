using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal static class FxMeshes
{
    private const int GroundFanSegments = 24;
    private const int GroundFanRings = 4;
    private const float MirroredUvEdge = 0.98f;
    private const float MirroredUvSpan = 0.96f;
    private const int TriangleCorners = 3;

    private static ArrayMesh? _quad;
    private static readonly Dictionary<bool, ArrayMesh> Fans = new();
    private static readonly Dictionary<int, ArrayMesh> ParticleMeshes = new();
    private static readonly Dictionary<(FxShapeDef Shape, int Surface), ArrayMesh> Surfaces = new();

    public static ArrayMesh Quad => _quad ??= Build(QuadArrays());

    public static ArrayMesh Fan(bool mirroredQuarter)
    {
        if (Fans.TryGetValue(mirroredQuarter, out var cached)) return cached;
        var units = FanUnits();
        var verts = new Vector3[units.Length];
        var uvs = new Vector2[units.Length];
        for (int v = 0; v < units.Length; v++)
        {
            verts[v] = new Vector3(units[v].X, 0f, units[v].Y);
            uvs[v] = GroundUv(units[v].X, units[v].Y, mirroredQuarter);
        }
        var arrays = NewArrays();
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = FanIndices();
        var mesh = Build(arrays);
        Fans[mirroredQuarter] = mesh;
        return mesh;
    }

    public static ArrayMesh Particles(int count)
    {
        if (ParticleMeshes.TryGetValue(count, out var cached)) return cached;
        var quad = QuadArrays();
        var qv = quad[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var quv = quad[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var qi = quad[(int)Mesh.ArrayType.Index].AsInt32Array();
        var verts = new Vector3[qv.Length * count];
        var uvs = new Vector2[qv.Length * count];
        var uv2 = new Vector2[qv.Length * count];
        var indices = new int[qi.Length * count];
        for (int p = 0; p < count; p++)
        {
            for (int v = 0; v < qv.Length; v++)
            {
                verts[p * qv.Length + v] = qv[v];
                uvs[p * qv.Length + v] = quv[v];
                uv2[p * qv.Length + v] = new Vector2(p, 0f);
            }
            for (int i = 0; i < qi.Length; i++) indices[p * qi.Length + i] = qi[i] + p * qv.Length;
        }
        var arrays = NewArrays();
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = Build(arrays);
        ParticleMeshes[count] = mesh;
        return mesh;
    }

    public static ArrayMesh Surface(FxShapeDef shape, int index)
    {
        if (Surfaces.TryGetValue((shape, index), out var cached)) return cached;
        var surface = shape.Surfaces[index];
        var arrays = NewArrays();
        arrays[(int)Mesh.ArrayType.Vertex] = surface.Vertices;
        arrays[(int)Mesh.ArrayType.TexUV] = surface.Uvs;
        arrays[(int)Mesh.ArrayType.Index] = Rewound(surface.Indices);
        var mesh = Build(arrays);
        Surfaces[(shape, index)] = mesh;
        return mesh;
    }

    private static int[] Rewound(int[] indices)
    {
        var wound = (int[])indices.Clone();
        for (int i = 0; i + TriangleCorners - 1 < wound.Length; i += TriangleCorners)
            (wound[i + 1], wound[i + 2]) = (wound[i + 2], wound[i + 1]);
        return wound;
    }

    internal static Vector2 GroundUv(float x, float z, bool mirroredQuarter)
        => mirroredQuarter
            ? new Vector2(MirroredUvEdge - MirroredUvSpan * Mathf.Abs(x), MirroredUvEdge - MirroredUvSpan * Mathf.Abs(z))
            : new Vector2(0.5f - 0.5f * x, 0.5f - 0.5f * z);

    private static Godot.Collections.Array QuadArrays()
    {
        using var quad = new QuadMesh { Size = Vector2.One };
        return quad.GetMeshArrays();
    }

    private static Godot.Collections.Array NewArrays()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        return arrays;
    }

    private static ArrayMesh Build(Godot.Collections.Array arrays)
    {
        int count = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
        var white = new Color[count];
        System.Array.Fill(white, Colors.White);
        arrays[(int)Mesh.ArrayType.Color] = white;
        arrays[(int)Mesh.ArrayType.Normal] = default;
        arrays[(int)Mesh.ArrayType.Tangent] = default;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static Vector2[] FanUnits()
    {
        int rim = GroundFanSegments;
        var units = new Vector2[1 + GroundFanRings * rim];
        for (int ring = 1; ring <= GroundFanRings; ring++)
        {
            float r = ring / (float)GroundFanRings;
            for (int i = 0; i < rim; i++)
            {
                float ang = i / (float)rim * Mathf.Tau;
                float cx = Mathf.Cos(ang), cz = Mathf.Sin(ang);
                float extent = Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
                units[1 + (ring - 1) * rim + i] = new Vector2(cx * r / extent, cz * r / extent);
            }
        }
        return units;
    }

    private static int[] FanIndices()
    {
        int rim = GroundFanSegments;
        var idx = new List<int>(GroundFanRings * rim * 6);
        for (int i = 0; i < rim; i++)
        {
            idx.Add(0); idx.Add(1 + i); idx.Add(1 + (i + 1) % rim);
        }
        for (int ring = 1; ring < GroundFanRings; ring++)
        {
            int inner = 1 + (ring - 1) * rim, outer = 1 + ring * rim;
            for (int i = 0; i < rim; i++)
            {
                int j = (i + 1) % rim;
                idx.Add(inner + i); idx.Add(outer + i); idx.Add(outer + j);
                idx.Add(inner + i); idx.Add(outer + j); idx.Add(inner + j);
            }
        }
        return idx.ToArray();
    }
}
