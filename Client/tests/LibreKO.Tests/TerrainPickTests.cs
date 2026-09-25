using Godot;
using Xunit;

namespace LibreKO.Tests;

public class TerrainPickTests
{
    private const int Size = 128;

    private static TerrainGrid Sloped()
    {
        var heights = new float[Size * Size];
        for (int z = 0; z < Size; z++)
            for (int x = 0; x < Size; x++)
                heights[z * Size + x] = x * 0.5f;
        var grid = new TerrainGrid();
        grid.SetHeights(new KoHeightmap { MapSize = Size, Heights = heights });
        return grid;
    }

    [Fact]
    public void SampleInterpolatesInsideAndFailsOutside()
    {
        var grid = Sloped();
        Assert.True(grid.SampleHeight(KoHeightmap.KoCellSize * 10.5f, 20f, out float y));
        Assert.Equal(5.25f, y, 4);
        Assert.False(grid.SampleHeight(-1f, 20f, out _));
        Assert.False(grid.SampleHeight(KoHeightmap.KoCellSize * Size, 20f, out _));
    }

    [Fact]
    public void WorldAndKoRoundTripThroughOrientation()
    {
        var grid = Sloped();
        grid.Orient(new Transform3D(new Basis(Vector3.Up, Mathf.Pi * 0.5f), new Vector3(10f, 0f, 5f)));
        var world = grid.KoToWorld(40f, 3f, 60f);
        var (koX, koZ) = grid.WorldToKo(world);
        Assert.Equal(40f, koX, 3);
        Assert.Equal(60f, koZ, 3);
    }

    [Fact]
    public void HeightAboveIsNaNOffTheMap()
    {
        Assert.True(float.IsNaN(Sloped().HeightAbove(new Vector3(10f, 0f, 10f))));
    }

    [Fact]
    public void MarchFindsTheSurfaceBelow()
    {
        var grid = Sloped();
        var from = grid.KoToWorld(200f, 100f, 200f);
        Assert.True(TerrainPick.March(grid, from, Vector3.Down, out var hit));
        Assert.True(grid.GroundY(hit, out float ground));
        Assert.Equal(ground, hit.Y, 2);
    }

    [Fact]
    public void MarchMissesWhenLookingAway()
    {
        var grid = Sloped();
        var from = grid.KoToWorld(200f, 100f, 200f);
        Assert.False(TerrainPick.March(grid, from, Vector3.Up, out _));
    }

    [Fact]
    public void FlatGroundNeedsADownwardRay()
    {
        Assert.True(TerrainPick.OnFlatGround(new Vector3(0f, 10f, 0f), new Vector3(0f, -1f, 1f).Normalized(), 0f, out var hit));
        Assert.Equal(10f, hit.Z, 3);
        Assert.False(TerrainPick.OnFlatGround(new Vector3(0f, 10f, 0f), Vector3.Forward, 0f, out _));
        Assert.False(TerrainPick.OnFlatGround(new Vector3(0f, 10f, 0f), Vector3.Up, 0f, out _));
    }
}
