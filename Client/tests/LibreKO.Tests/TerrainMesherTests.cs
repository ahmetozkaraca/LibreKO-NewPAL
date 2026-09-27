using System;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class TerrainMesherTests
{
    private const int MapSize = 65;
    private const float Cell = KoHeightmap.KoCellSize;

    private static float[] Heights(Func<int, int, float> f)
    {
        var h = new float[MapSize * MapSize];
        for (int z = 0; z < MapSize; z++)
            for (int x = 0; x < MapSize; x++)
                h[z * MapSize + x] = f(x, z);
        return h;
    }

    private static float Hills(int x, int z) => 3f * MathF.Sin(x * 0.4f) + 2f * MathF.Cos(z * 0.3f) + 0.05f * x * z;

    private static (int X, int Z) GridOf(Vector3 p) =>
        ((int)MathF.Round(-p.X / Cell), (int)MathF.Round(p.Z / Cell));

    [Fact]
    public void ChunksCoverTheMap()
    {
        var mesher = new TerrainMesher(Heights(Hills), MapSize, Cell, withColors: false);

        Assert.Equal(2, mesher.ChunksPerSide);
        Assert.NotNull(mesher.Build(1, 1));
    }

    [Fact]
    public void GridVerticesSitOnTheHeightmapAndAreShared()
    {
        var heights = Heights(Hills);
        var chunk = new TerrainMesher(heights, MapSize, Cell, withColors: false).Build(0, 0)!;
        var lod = chunk.Lods[0];
        int side = TerrainMesher.ChunkCells + 1;

        for (int v = 0; v < side * side; v++)
        {
            var (x, z) = GridOf(lod.Positions[v]);
            Assert.Equal(heights[z * MapSize + x], lod.Positions[v].Y, 4);
        }
        Assert.True(lod.Positions.Length < TerrainMesher.ChunkCells * TerrainMesher.ChunkCells * 6);
    }

    [Fact]
    public void TopTrianglesFaceUpAndSkirtsFaceOutwards()
    {
        var chunk = new TerrainMesher(Heights(Hills), MapSize, Cell, withColors: false).Build(0, 0)!;
        var centre = chunk.Bounds.GetCenter();

        foreach (var lod in chunk.Lods)
        {
            int side = TerrainMesher.Samples(0, TerrainMesher.ChunkCells, lod.Step).Length;
            int gridIndices = (side - 1) * (side - 1) * 6;
            for (int i = 0; i < lod.Indices.Length; i += 3)
            {
                var a = lod.Positions[lod.Indices[i]];
                var b = lod.Positions[lod.Indices[i + 1]];
                var c = lod.Positions[lod.Indices[i + 2]];
                var n = TerrainMesher.FrontNormal(a, b, c);
                if (i < gridIndices)
                {
                    Assert.True(n.Y > 0f);
                    continue;
                }
                var mid = (a + b + c) / 3f - centre;
                Assert.True(n.X * mid.X + n.Z * mid.Z > 0f);
            }
        }
    }

    [Fact]
    public void IndicesStayInsideTheVertexArrays()
    {
        var chunk = new TerrainMesher(Heights(Hills), MapSize, Cell, withColors: true).Build(1, 0)!;

        foreach (var lod in chunk.Lods)
        {
            Assert.Equal(0, lod.Indices.Length % 3);
            Assert.All(lod.Indices, i => Assert.InRange(i, 0, lod.Positions.Length - 1));
            Assert.Equal(lod.Positions.Length, lod.Normals.Length);
            Assert.Equal(lod.Positions.Length, lod.Colors!.Length);
        }
    }

    [Fact]
    public void TileMappedTerrainCarriesNoVertexColour()
    {
        var chunk = new TerrainMesher(Heights(Hills), MapSize, Cell, withColors: false).Build(0, 0)!;

        Assert.All(chunk.Lods, lod => Assert.Null(lod.Colors));
    }

    [Fact]
    public void FlatGroundGetsEveryDetailLevel()
    {
        var chunk = new TerrainMesher(Heights((_, _) => 5f), MapSize, Cell, withColors: false).Build(0, 0)!;

        Assert.Equal(new[] { 1, 2, 4 }, Array.ConvertAll(chunk.Lods, l => l.Step));
        Assert.Equal(0f, chunk.Lods[0].Start);
        Assert.True(chunk.Lods[1].Start < chunk.Lods[2].Start);
    }

    [Fact]
    public void SteepGroundKeepsFullDetail()
    {
        var chunk = new TerrainMesher(Heights((x, z) => (x + z) % 2 == 0 ? 0f : 40f), MapSize, Cell, withColors: false)
            .Build(0, 0)!;

        Assert.Single(chunk.Lods);
    }

    [Fact]
    public void CoarserLevelsOnlyStartFartherAway()
    {
        var chunk = new TerrainMesher(Heights(Hills), MapSize, Cell, withColors: false).Build(0, 0)!;

        for (int i = 1; i < chunk.Lods.Length; i++)
            Assert.True(chunk.Lods[i].Start > chunk.Lods[i - 1].Start);
    }

    [Fact]
    public void SkirtsReachBelowTheWorstLodError()
    {
        var heights = Heights(Hills);
        var mesher = new TerrainMesher(heights, MapSize, Cell, withColors: false);
        var chunk = mesher.Build(0, 0)!;
        var lod = chunk.Lods[0];
        int side = TerrainMesher.ChunkCells + 1;
        float coarseError = mesher.MaxError(0, 0, TerrainMesher.ChunkCells, TerrainMesher.ChunkCells, 4);

        for (int v = side * side; v < lod.Positions.Length; v++)
        {
            var (x, z) = GridOf(lod.Positions[v]);
            float drop = heights[z * MapSize + x] - lod.Positions[v].Y;
            Assert.True(drop >= TerrainMesher.SkirtPad);
            Assert.True(drop <= coarseError + TerrainMesher.SkirtPad + 0.001f);
        }
    }

    [Fact]
    public void TheOccluderNeverRisesAboveTheGround()
    {
        var heights = Heights(Hills);
        var chunk = new TerrainMesher(heights, MapSize, Cell, withColors: false).Build(0, 0)!;
        var verts = chunk.OccluderVertices;
        var idx = chunk.OccluderIndices;

        for (int i = 0; i < idx.Length; i += 3)
        {
            var tri = new[] { verts[idx[i]], verts[idx[i + 1]], verts[idx[i + 2]] };
            float top = MathF.Max(tri[0].Y, MathF.Max(tri[1].Y, tri[2].Y));
            int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
            foreach (var p in tri)
            {
                var (gx, gz) = GridOf(p);
                x0 = Math.Min(x0, gx); x1 = Math.Max(x1, gx);
                z0 = Math.Min(z0, gz); z1 = Math.Max(z1, gz);
            }
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    Assert.True(top <= heights[z * MapSize + x] - TerrainMesher.OccluderSink + 0.0001f);
        }
    }

    [Fact]
    public void BoundsHoldEveryVertex()
    {
        var chunk = new TerrainMesher(Heights(Hills), MapSize, Cell, withColors: false).Build(1, 1)!;
        var grown = chunk.Bounds.Grow(0.001f);

        foreach (var lod in chunk.Lods)
            Assert.All(lod.Positions, p => Assert.True(grown.HasPoint(p)));
    }

    [Theory]
    [InlineData(0, 32, 1, 33)]
    [InlineData(0, 32, 4, 9)]
    [InlineData(0, 30, 4, 9)]
    [InlineData(32, 64, 2, 17)]
    public void SamplesAlwaysEndOnTheChunkEdge(int from, int to, int step, int count)
    {
        var samples = TerrainMesher.Samples(from, to, step);

        Assert.Equal(count, samples.Length);
        Assert.Equal(from, samples[0]);
        Assert.Equal(to, samples[^1]);
    }

    [Fact]
    public void OccluderAloneSitsUnderTheGroundAndStopsAtTheMapEdge()
    {
        var mesher = new TerrainMesher(Heights(Hills), MapSize, Cell, withColors: false);
        var occluder = mesher.Occluder(0, 0);
        Assert.NotNull(occluder);
        var (vertices, indices) = occluder!.Value;
        Assert.NotEmpty(indices);
        foreach (var v in vertices)
        {
            var (x, z) = GridOf(v);
            Assert.True(v.Y < Hills(x, z));
        }
        Assert.Null(mesher.Occluder(mesher.ChunksPerSide, 0));
    }
}
