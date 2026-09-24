using Xunit;

namespace LibreKO.Tests;

public class RenderRangeTests
{
    [Theory]
    [InlineData(0.35f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void FogIsSolidBeforeAChunkCanPopIn(float viewDistance)
    {
        float range = RenderRange.Terrain(viewDistance);
        float closestPopIn = range - RenderRange.Hysteresis - RenderRange.ChunkReach;

        Assert.True(RenderRange.FogEnd(range) <= closestPopIn || RenderRange.FogEnd(range) == RenderRange.MinFogEnd);
    }

    [Theory]
    [InlineData(0.35f)]
    [InlineData(1f)]
    public void TheCameraSeesThePartOfTheFarthestChunkStillShown(float viewDistance)
    {
        float range = RenderRange.Terrain(viewDistance);

        Assert.True(RenderRange.CameraFar(range) > range + RenderRange.Hysteresis + RenderRange.ChunkReach);
    }

    [Fact]
    public void ClearWeatherLeavesTheNearFieldUnfogged()
    {
        var fog = RenderRange.Fog(800f, 0f);

        Assert.Equal(800f, fog.End);
        Assert.Equal(800f * RenderRange.ClearFogBeginFraction, fog.Begin, 3);
        Assert.Equal(RenderRange.ClearFogCurve, fog.Curve);
    }

    [Fact]
    public void HazePullsTheFogTowardsTheCamera()
    {
        var clear = RenderRange.Fog(800f, 0f);
        var storm = RenderRange.Fog(800f, 1f);

        Assert.Equal(0f, storm.Begin);
        Assert.True(storm.End <= RenderRange.HazeFogEnd);
        Assert.True(storm.Curve < clear.Curve);
    }

    [Fact]
    public void HazeNeverPushesTheFogPastTheViewDistance()
    {
        var fog = RenderRange.Fog(300f, 1f);

        Assert.Equal(300f, fog.End);
    }

    [Fact]
    public void LodLevelsHandOverWithoutGapsOrHysteresis()
    {
        float[] starts = { 0f, 250f, 500f };

        var near = RenderRange.Lod(starts, 0, 900f);
        var mid = RenderRange.Lod(starts, 1, 900f);
        var far = RenderRange.Lod(starts, 2, 900f);

        Assert.Equal((true, 0f, 250f, 0f), (near.Visible, near.Begin, near.End, near.EndMargin));
        Assert.Equal((true, 250f, 500f, 0f), (mid.Visible, mid.Begin, mid.End, mid.EndMargin));
        Assert.Equal((true, 500f, 900f, RenderRange.Hysteresis), (far.Visible, far.Begin, far.End, far.EndMargin));
    }

    [Fact]
    public void LevelsBeyondTheViewDistanceAreHidden()
    {
        float[] starts = { 0f, 250f, 500f };

        var near = RenderRange.Lod(starts, 0, 400f);
        var mid = RenderRange.Lod(starts, 1, 400f);
        var far = RenderRange.Lod(starts, 2, 400f);

        Assert.Equal(400f, mid.End);
        Assert.Equal(RenderRange.Hysteresis, mid.EndMargin);
        Assert.True(near.Visible);
        Assert.False(far.Visible);
    }

    [Fact]
    public void ASingleLevelCoversTheWholeRange()
    {
        var only = RenderRange.Lod(new[] { 0f }, 0, 500f);

        Assert.Equal((true, 0f, 500f, RenderRange.Hysteresis), (only.Visible, only.Begin, only.End, only.EndMargin));
    }
}
