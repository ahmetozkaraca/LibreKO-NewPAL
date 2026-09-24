using System;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class WaterMesherTests
{
    private static Vector3[] Patch(int cols, int rows, float spacing, bool mirrored)
    {
        var verts = new Vector3[cols * rows];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                verts[r * cols + c] = new Vector3((mirrored ? -c : c) * spacing, 2f, r * spacing);
        return verts;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryTriangleFacesUpWhicheverWayThePatchRuns(bool mirrored)
    {
        foreach (var tile in WaterMesher.Build(Patch(4, 5, 40f, mirrored), 4, 5))
            for (int i = 0; i < tile.Indices.Length; i += 3)
                Assert.True(WaterMesher.FacesUp(tile.Vertices[tile.Indices[i]], tile.Vertices[tile.Indices[i + 1]],
                    tile.Vertices[tile.Indices[i + 2]]));
    }

    [Fact]
    public void LargePatchesAreSplitIntoTiles()
    {
        var tiles = WaterMesher.Build(Patch(4, 6, 100f, false), 4, 6);

        Assert.True(tiles.Count > 1);
        foreach (var tile in tiles)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var v in tile.Vertices)
            {
                minX = MathF.Min(minX, v.X); maxX = MathF.Max(maxX, v.X);
                minZ = MathF.Min(minZ, v.Z); maxZ = MathF.Max(maxZ, v.Z);
            }
            Assert.True(maxX - minX <= WaterMesher.TileSize + 0.01f);
            Assert.True(maxZ - minZ <= WaterMesher.TileSize + 0.01f);
        }
    }

    [Fact]
    public void TilesCoverThePatchExactlyOnce()
    {
        var tiles = WaterMesher.Build(Patch(4, 6, 100f, false), 4, 6);
        double area = 0;
        foreach (var tile in tiles)
            for (int i = 0; i < tile.Indices.Length; i += 3)
            {
                var n = TerrainMesher.FrontNormal(tile.Vertices[tile.Indices[i]], tile.Vertices[tile.Indices[i + 1]],
                    tile.Vertices[tile.Indices[i + 2]]);
                area += n.Length() / 2.0;
            }

        Assert.Equal(300.0 * 500.0, area, 0);
    }

    [Theory]
    [InlineData(10, 4, 3)]
    [InlineData(4, 4, 1)]
    [InlineData(1, 50, 1)]
    public void SpansSplitEvenlyAndCoverEverything(int quads, int max, int pieces)
    {
        var spans = WaterMesher.Spans(quads, max);

        Assert.Equal(pieces, spans.Count);
        int next = 0;
        foreach (var (start, count) in spans)
        {
            Assert.Equal(next, start);
            Assert.InRange(count, 1, max);
            next = start + count;
        }
        Assert.Equal(quads, next);
    }
}
