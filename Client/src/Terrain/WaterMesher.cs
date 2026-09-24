using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public sealed class WaterTile
{
    public required Vector3[] Vertices;
    public required Vector2[] Uvs;
    public required Vector3[] Normals;
    public required int[] Indices;
}

public static class WaterMesher
{
    public const float TileSize = 128f;
    private const float TargetQuad = 2.5f;
    private const int MaxSubdiv = 8;
    private const float UvScale = 0.25f;

    public static List<WaterTile> Build(Vector3[] corners, int cols, int rows)
    {
        float edgeSum = 0f;
        int edgeCount = 0;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols - 1; c++)
            {
                edgeSum += corners[r * cols + c].DistanceTo(corners[r * cols + c + 1]);
                edgeCount++;
            }
        float avgEdge = edgeCount > 0 ? edgeSum / edgeCount : TargetQuad;
        int s = Math.Clamp((int)MathF.Round(avgEdge / TargetQuad), 1, MaxSubdiv);

        int nc = (cols - 1) * s + 1;
        int nr = (rows - 1) * s + 1;
        var grid = new Vector3[nc * nr];
        for (int row = 0; row < nr; row++)
        {
            int rr = Math.Min(row / s, rows - 2);
            float fz = (row - rr * s) / (float)s;
            for (int col = 0; col < nc; col++)
            {
                int cc = Math.Min(col / s, cols - 2);
                float fx = (col - cc * s) / (float)s;
                var a = corners[rr * cols + cc].Lerp(corners[rr * cols + cc + 1], fx);
                var b = corners[(rr + 1) * cols + cc].Lerp(corners[(rr + 1) * cols + cc + 1], fx);
                grid[row * nc + col] = a.Lerp(b, fz);
            }
        }

        bool flip = !FacesUp(grid[0], grid[nc], grid[1]);
        float quad = avgEdge / s;
        int maxQuads = Math.Max(1, (int)(TileSize / Math.Max(quad, float.Epsilon)));
        var tiles = new List<WaterTile>();
        foreach (var (c0, cn) in Spans(nc - 1, maxQuads))
            foreach (var (r0, rn) in Spans(nr - 1, maxQuads))
                tiles.Add(Tile(grid, nc, c0, cn, r0, rn, flip));
        return tiles;
    }

    public static bool FacesUp(Vector3 a, Vector3 b, Vector3 c) => TerrainMesher.FrontNormal(a, b, c).Y >= 0f;

    public static List<(int Start, int Count)> Spans(int quads, int maxQuads)
    {
        int pieces = Math.Max(1, (quads + maxQuads - 1) / maxQuads);
        var spans = new List<(int, int)>(pieces);
        int start = 0;
        for (int i = 0; i < pieces; i++)
        {
            int end = (int)((long)quads * (i + 1) / pieces);
            spans.Add((start, end - start));
            start = end;
        }
        return spans;
    }

    private static WaterTile Tile(Vector3[] grid, int nc, int c0, int cn, int r0, int rn, bool flip)
    {
        int w = cn + 1, d = rn + 1;
        var verts = new Vector3[w * d];
        var uvs = new Vector2[w * d];
        var normals = new Vector3[w * d];
        for (int j = 0; j < d; j++)
            for (int i = 0; i < w; i++)
            {
                var p = grid[(r0 + j) * nc + c0 + i];
                int v = j * w + i;
                verts[v] = p;
                uvs[v] = new Vector2(p.X, p.Z) * UvScale;
                normals[v] = Vector3.Up;
            }

        var indices = new int[cn * rn * 6];
        int k = 0;
        for (int j = 0; j < rn; j++)
            for (int i = 0; i < cn; i++)
            {
                int v00 = j * w + i, v10 = v00 + 1, v01 = v00 + w, v11 = v01 + 1;
                indices[k++] = v00; indices[k++] = flip ? v10 : v01; indices[k++] = flip ? v01 : v10;
                indices[k++] = v10; indices[k++] = flip ? v11 : v01; indices[k++] = flip ? v01 : v11;
            }
        return new WaterTile { Vertices = verts, Uvs = uvs, Normals = normals, Indices = indices };
    }
}
