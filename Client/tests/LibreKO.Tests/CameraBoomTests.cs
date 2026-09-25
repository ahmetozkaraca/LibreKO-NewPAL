using Godot;
using Xunit;

namespace LibreKO.Tests;

public class CameraBoomTests
{
    private static TerrainGrid Flat(float height, int size = 64)
    {
        var heights = new float[size * size];
        System.Array.Fill(heights, height);
        var grid = new TerrainGrid();
        grid.SetHeights(new KoHeightmap { MapSize = size, Heights = heights });
        return grid;
    }

    [Fact]
    public void ZoomStaysInsideLimits()
    {
        Assert.Equal(CameraBoom.MinDist, CameraBoom.Zoom(CameraBoom.MinDist, zoomIn: true, CameraBoom.MaxDist));
        Assert.Equal(CameraBoom.MaxDist, CameraBoom.Zoom(CameraBoom.MaxDist, zoomIn: false, CameraBoom.MaxDist));
        Assert.Equal(4f * CameraBoom.ZoomInFactor, CameraBoom.Zoom(4f, zoomIn: true, CameraBoom.MaxDist), 4);
    }

    [Fact]
    public void AimHeightRisesWithDistance()
    {
        Assert.Equal(CameraBoom.MinAimHeight, CameraBoom.AimHeightFor(CameraBoom.MinDist));
        Assert.Equal(CameraBoom.AimHeight, CameraBoom.AimHeightFor(CameraBoom.MaxDist));
    }

    [Fact]
    public void BoomPointsUpAndBehind()
    {
        var dir = CameraBoom.Direction(0f, CameraBoom.DefaultPitch, CameraBoom.MaxDist);
        Assert.Equal(1f, dir.Length(), 4);
        Assert.True(dir.Y > 0f);
        Assert.True(dir.Z > 0f);
    }

    [Fact]
    public void HalfTurnEasesToHalfCircle()
    {
        float duration = CameraBoom.HalfTurnDuration(360f);
        Assert.Equal(0.5f, duration, 4);
        Assert.Equal(-Mathf.Pi * 0.5f, CameraBoom.HalfTurnYaw(0f, duration * 0.5f, duration, out bool midway), 4);
        Assert.False(midway);
        Assert.Equal(-Mathf.Pi, CameraBoom.HalfTurnYaw(0f, duration * 2f, duration, out bool done), 4);
        Assert.True(done);
    }

    [Fact]
    public void TerrainShortensTheBoomBeforeTheGround()
    {
        var grid = Flat(0f);
        var target = new Vector3(-100f, 1f, 100f);
        var down = new Vector3(0f, -1f, 0f);
        Assert.Equal(CameraBoom.MinDist, CameraBoom.TerrainClear(grid, target, down, 8f));
        var up = new Vector3(0f, 1f, 0f);
        Assert.Equal(8f, CameraBoom.TerrainClear(grid, target, up, 8f));
        Assert.Equal(8f, CameraBoom.TerrainClear(null, target, down, 8f));
    }

    [Fact]
    public void ObstacleNearTheEndIsIgnored()
    {
        Assert.Equal(8f, CameraBoom.ObstacleClear(8f, 7f));
        Assert.Equal(3f, CameraBoom.ObstacleClear(8f, 3f));
        Assert.Equal(CameraBoom.MinDist, CameraBoom.ObstacleClear(8f, 0.2f));
    }

    [Fact]
    public void BoomSnapsInAndEasesOut()
    {
        Assert.Equal(2f, CameraBoom.Settle(8f, 2f, 0.1f));
        Assert.Equal(2f + CameraBoom.ReturnSpeed * 0.1f, CameraBoom.Settle(2f, 8f, 0.1f), 4);
    }

    [Fact]
    public void EyeIsLiftedAboveTheGround()
    {
        var grid = Flat(10f);
        var eye = CameraBoom.AboveTerrain(grid, new Vector3(-100f, 9f, 100f));
        Assert.Equal(10f + CameraBoom.NearPad, eye.Y, 4);
        var high = new Vector3(-100f, 50f, 100f);
        Assert.Equal(high, CameraBoom.AboveTerrain(grid, high));
    }
}
