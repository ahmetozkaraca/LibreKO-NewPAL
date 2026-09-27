using System;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class Terrain3DLayoutTests
{
    private const int MapSize = 65;
    private const float Cell = 1f;
    private const int Region = 64;
    private const int ApronSize = 17;
    private const float ApronCell = 8f;
    private const float ApronOrigin = -32f;
    private const float Blend = 12f;
    private const int Grass = 1;
    private const int Rock = 8;

    private static KoHeightmap Map()
    {
        var h = new float[MapSize * MapSize];
        for (int z = 0; z < MapSize; z++)
            for (int x = 0; x < MapSize; x++)
                h[z * MapSize + x] = 20f + 3f * MathF.Sin(x * 0.2f) + 0.1f * z;
        return new KoHeightmap { MapSize = MapSize, CellSize = Cell, Heights = h };
    }

    private static Terrain3DLayout.ApronField Apron()
    {
        var h = new float[ApronSize * ApronSize];
        for (int z = 0; z < ApronSize; z++)
            for (int x = 0; x < ApronSize; x++)
                h[z * ApronSize + x] = 40f + x - z;
        return new Terrain3DLayout.ApronField
        {
            Heights = h, Size = ApronSize, Cell = ApronCell, OriginX = ApronOrigin, OriginZ = ApronOrigin,
            Blend = Blend, BaseLayer = Grass, SteepLayer = Rock, SlopeLow = 0.2f, SlopeHigh = 0.8f,
        };
    }

    [Fact]
    public void ControlPacksTheTerrain3DBitLayout()
    {
        uint c = Terrain3DLayout.Control(5, 9, 200);
        Assert.Equal((5u << 27) | (9u << 22) | (200u << 14), c);
        Assert.Equal(5, Terrain3DLayout.BaseOf(c));
        Assert.Equal(9, Terrain3DLayout.OverlayOf(c));
        Assert.Equal(200, Terrain3DLayout.BlendOf(c));
        Assert.Equal(255, Terrain3DLayout.BlendOf(Terrain3DLayout.Control(0, 0, 999)));
    }

    [Fact]
    public void PlanCoversTheApronInWholeRegionsAndMirrorsX()
    {
        var area = Terrain3DLayout.Plan(Map(), Apron(), Region);
        Assert.Equal(2 * Region, area.Side);
        Assert.Equal(96f, area.KoMaxX);
        Assert.Equal(-96f, area.GodotOriginX);
        Assert.Equal(ApronOrigin, area.GodotOriginZ);
        Assert.Equal(95f, area.KoX(1));
        Assert.Equal(-31f, area.KoZ(1));
    }

    [Fact]
    public void PlanWithoutApronStillCoversTheMap()
    {
        var hm = Map();
        var area = Terrain3DLayout.Plan(hm, null, Region);
        Assert.Equal(2 * Region, area.Side);
        Assert.Equal(hm.WorldExtent, area.KoMaxX);
        Assert.True(area.KoX(area.Side - 1) <= 0f);
    }

    [Fact]
    public void HeightsInsideTheZoneAreTheHeightsTheClientSamples()
    {
        var hm = Map();
        var apron = Apron();
        var area = Terrain3DLayout.Plan(hm, apron, Region);
        var heights = Terrain3DLayout.Heights(hm, apron, area);
        var grid = new TerrainGrid();
        grid.SetHeights(hm);
        int checkedCount = 0;
        for (int j = 0; j < area.Side; j++)
            for (int i = 0; i < area.Side; i++)
            {
                float x = area.KoX(i), z = area.KoZ(j);
                if (x < 0f || z < 0f || x >= hm.WorldExtent || z >= hm.WorldExtent) continue;
                Assert.True(grid.SampleHeight(x, z, out float y));
                Assert.Equal(y, heights[j * area.Side + i], 4);
                checkedCount++;
            }
        Assert.Equal((MapSize - 1) * (MapSize - 1), checkedCount);
    }

    [Fact]
    public void HeightsLeaveTheEdgeSmoothlyAndReachTheApron()
    {
        var hm = Map();
        var apron = Apron();
        float edge = hm.HeightAt(MapSize - 1, 30);
        Assert.Equal(edge, Terrain3DLayout.HeightAt(hm, apron, hm.WorldExtent + 0.4f, 30f), 1);
        float far = hm.WorldExtent + Blend + 5f;
        Assert.Equal(apron.Sample(far, 30f), Terrain3DLayout.HeightAt(hm, apron, far, 30f), 4);
        Assert.Equal(hm.HeightAt(0, 0), Terrain3DLayout.HeightAt(hm, null, -20f, -20f), 4);
    }

    [Fact]
    public void ControlsKeepTheZonePaintAndPaintTheApronBySlope()
    {
        var hm = Map();
        var control = new uint[MapSize * MapSize];
        for (int k = 0; k < control.Length; k++) control[k] = Terrain3DLayout.Control(k % 7, 3, 64);

        var flat = Apron();
        Array.Fill(flat.Heights, 40f);
        var area = Terrain3DLayout.Plan(hm, flat, Region);
        var result = Terrain3DLayout.Controls(hm, control, flat, Terrain3DLayout.Heights(hm, flat, area), area);
        int row = (int)(20f - area.KoMinZ);
        Assert.Equal(control[20 * MapSize + 10], result[row * area.Side + (int)(area.KoMaxX - 10f)]);
        uint outside = result[row * area.Side + 2];
        Assert.Equal(Grass, Terrain3DLayout.BaseOf(outside));
        Assert.Equal(Rock, Terrain3DLayout.OverlayOf(outside));
        Assert.Equal(0, Terrain3DLayout.BlendOf(outside));

        var steep = Apron();
        for (int z = 0; z < ApronSize; z++)
            for (int x = 0; x < ApronSize; x++)
                steep.Heights[z * ApronSize + x] = 10f * x;
        result = Terrain3DLayout.Controls(hm, control, steep, Terrain3DLayout.Heights(hm, steep, area), area);
        Assert.Equal((int)Terrain3DLayout.BlendMask, Terrain3DLayout.BlendOf(result[row * area.Side + 2]));
    }

    [Fact]
    public void ColorsCopyTheZoneAndStayNeutralOutside()
    {
        var hm = Map();
        var area = Terrain3DLayout.Plan(hm, Apron(), Region);
        var colors = new byte[MapSize * MapSize * Terrain3DLayout.ColorChannels];
        Array.Fill(colors, (byte)7);
        var result = Terrain3DLayout.Colors(hm, colors, area);
        int row = (int)(20f - area.KoMinZ);
        int inside = (row * area.Side + (int)(area.KoMaxX - 10f)) * Terrain3DLayout.ColorChannels;
        Assert.Equal(7, result[inside]);
        int outside = (row * area.Side + 1) * Terrain3DLayout.ColorChannels;
        Assert.Equal(Terrain3DLayout.FullChannel, result[outside]);
        Assert.Equal(Terrain3DLayout.NeutralRoughness, result[outside + 3]);
    }

    [Fact]
    public void MinPoolKeepsTheLowestGroundAroundEachSample()
    {
        const int n = 9;
        var h = new float[n * n];
        Array.Fill(h, 10f);
        h[4 * n + 5] = 2f;
        var pooled = Terrain3DLayout.MinPool(h, n, 4, out int size);
        Assert.Equal(3, size);
        Assert.Equal(2f, pooled[1 * size + 1]);
        Assert.Equal(10f, pooled[0]);
    }
}
