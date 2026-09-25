using Godot;
using Xunit;

namespace LibreKO.Tests;

public class PlateBufferTests
{
    [Fact]
    public void TextInstancesCarrySizeOffsetAndAtlasRectInTheBasis()
    {
        var buffer = new PlateBuffer();

        buffer.AddText(new Vector3(1f, 2f, 3f), new Vector2(64f, 18f), new Vector2(0f, 13f),
            new Rect2(0.25f, 0.5f, 0.125f, 0.0625f), new Color(0.5f, 0.6f, 0.7f, 0.8f));

        var d = buffer.Data.Slice(0, PlateBuffer.Stride).ToArray();
        Assert.Equal(new[] { 64f, 0f, 0.25f, 1f, 18f, 13f, 0.5f, 2f, 0f, 0f, 0f, 3f }, d[..12]);
        Assert.Equal(new[] { 0.5f, 0.6f, 0.7f, 0.8f }, d[12..16]);
        Assert.Equal(new[] { 0.125f, 0.0625f, 0f, 0f }, d[16..20]);
    }

    [Fact]
    public void BarInstancesCarryFillAndFade()
    {
        var buffer = new PlateBuffer();

        buffer.AddBar(new Vector3(4f, 5f, 6f), new Vector2(0.9f, 0.075f), 0.3f, 0.5f);

        var d = buffer.Data.Slice(0, PlateBuffer.Stride).ToArray();
        Assert.Equal(0.9f, d[0]);
        Assert.Equal(0.075f, d[4]);
        Assert.Equal(new[] { 4f, 5f, 6f }, new[] { d[3], d[7], d[11] });
        Assert.Equal(0.5f, d[15]);
        Assert.Equal(0.3f, d[16]);
    }

    [Fact]
    public void TheBufferGrowsAndAlwaysMatchesItsCapacity()
    {
        var buffer = new PlateBuffer();
        for (int i = 0; i <= PlateBuffer.InitialCapacity; i++)
            buffer.AddBar(new Vector3(i, 0f, 0f), Vector2.One, 1f, 1f);

        Assert.Equal(PlateBuffer.InitialCapacity + 1, buffer.Count);
        Assert.Equal(PlateBuffer.InitialCapacity * 2, buffer.Capacity);
        Assert.Equal(buffer.Capacity * PlateBuffer.Stride, buffer.Data.Length);
        Assert.Equal(PlateBuffer.InitialCapacity, buffer.Data[PlateBuffer.InitialCapacity * PlateBuffer.Stride + 3]);
    }
}
