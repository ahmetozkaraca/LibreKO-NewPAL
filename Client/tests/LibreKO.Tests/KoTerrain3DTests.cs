using System.Text;
using Xunit;

namespace LibreKO.Tests;

public class KoTerrain3DTests
{
    private const string Materials = """
        {"version": 1, "materials": [
          {"name": "grass", "albedo": "grass_a.dds", "normal": "grass_n.dds", "metresPerRepeat": 4.0,
           "tint": [0.9, 0.8, 0.7], "normalDepth": 1.2},
          {"name": "rock", "albedo": "rock_a.dds", "normal": "rock_n.dds", "metresPerRepeat": 8.0}]}
        """;

    private const string Zone = """
        {"version": 1, "cellSize": 1.0, "regionSize": 256, "meshSize": 48, "control": "control.png",
         "color": "color.png", "layers": ["rock", "grass"],
         "apron": {"file": "apron.png", "cellSize": 8.0, "originX": -512.0, "originZ": -256.0, "blend": 24.0,
                   "baseLayer": 1, "steepLayer": 0, "slopeLow": 0.3, "slopeHigh": 0.75},
         "shader": {"blend_sharpness": 0.8, "enable_projection": true, "macro_variation1": [0.9, 0.95, 0.85]}}
        """;

    private static KoTerrain3D? Parse(string zone, string materials = Materials) =>
        KoTerrain3D.Parse(Encoding.UTF8.GetBytes(zone), Encoding.UTF8.GetBytes(materials));

    [Fact]
    public void ParseResolvesLayersFromTheMaterialIndex()
    {
        var t = Parse(Zone)!;
        Assert.Equal(1f, t.CellSize);
        Assert.Equal(256, t.RegionSize);
        Assert.Equal(48, t.MeshSize);
        Assert.Equal(KoTerrain3D.DefaultMeshLods, t.MeshLods);
        Assert.Equal("control.png", t.Control);
        Assert.Equal("color.png", t.ColorMap);
        Assert.Equal(new[] { "rock", "grass" }, System.Array.ConvertAll(t.Layers, l => l.Name));
        Assert.Equal("grass_a.dds", t.Layers[1].Albedo);
        Assert.Equal(4f, t.Layers[1].MetresPerRepeat);
        Assert.Equal(0.8f, t.Layers[1].Tint.G, 4);
        Assert.Equal(1.2f, t.Layers[1].NormalDepth, 4);
        Assert.Equal(1f, t.Layers[0].NormalDepth);
        Assert.Equal(1f, t.Layers[0].Tint.R);
    }

    [Fact]
    public void ParseReadsTheApronAndShaderParameters()
    {
        var t = Parse(Zone)!;
        var a = t.Border!.Value;
        Assert.Equal("apron.png", a.File);
        Assert.Equal(-512f, a.OriginX);
        Assert.Equal(-256f, a.OriginZ);
        Assert.Equal(1, a.BaseLayer);
        Assert.Equal(0.75f, a.SlopeHigh, 4);
        Assert.Equal(3, t.Shader.Length);
        Assert.Equal(0.8f, t.Shader[0].Numbers[0], 4);
        Assert.True(t.Shader[1].Flag);
        Assert.Equal(3, t.Shader[2].Numbers.Length);
    }

    [Fact]
    public void ParseRejectsMissingLayersAndBadAprons()
    {
        Assert.Null(Parse(Zone.Replace("\"rock\", \"grass\"", "\"rock\", \"snow\"")));
        Assert.Null(Parse(Zone.Replace("\"steepLayer\": 0", "\"steepLayer\": 5")));
        Assert.Null(Parse(Zone.Replace("\"slopeHigh\": 0.75", "\"slopeHigh\": 0.1")));
        Assert.Null(Parse("not json"));
    }

    [Fact]
    public void CellSizeComesFromTheZoneDescriptor()
    {
        Assert.Equal(1f, KoTerrain3D.ParseCellSize(Encoding.UTF8.GetBytes(Zone)));
        Assert.Null(KoTerrain3D.ParseCellSize(Encoding.UTF8.GetBytes("{\"cellSize\": 0}")));
        Assert.Null(KoTerrain3D.ParseCellSize(Encoding.UTF8.GetBytes("[")));
    }

    [Fact]
    public void GridSamplesAFineHeightmapAtItsOwnCellSize()
    {
        const int n = 9;
        var h = new float[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                h[z * n + x] = x;
        var grid = new TerrainGrid();
        grid.SetHeights(new KoHeightmap { MapSize = n, CellSize = 1f, Heights = h });
        Assert.True(grid.SampleHeight(3.5f, 2f, out float y));
        Assert.Equal(3.5f, y, 4);
        Assert.False(grid.SampleHeight(8.5f, 2f, out _));
    }
}
