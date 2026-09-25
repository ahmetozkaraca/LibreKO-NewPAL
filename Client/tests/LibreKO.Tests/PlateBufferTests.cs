using Godot;
using Xunit;

namespace LibreKO.Tests;

public class PlateBufferTests
{
    [Fact]
    public void TextInstancesCarrySizeOffsetAtlasRectAndTheirPlateSlot()
    {
        var buffer = new PlateBuffer();

        buffer.AddText(7, new Vector2(64f, 18f), new Vector2(0f, 13f),
            new Rect2(0.25f, 0.5f, 0.125f, 0.0625f), new Color(0.5f, 0.6f, 0.7f, 0.8f));

        var d = buffer.Data.Slice(0, PlateBuffer.Stride).ToArray();
        Assert.Equal(new[] { 64f, 0f, 0.25f, 0f, 18f, 13f, 0.5f, 0f, 0f, 0f, 0f, 0f }, d[..12]);
        Assert.Equal(new[] { 0.5f, 0.6f, 0.7f, 0.8f }, d[12..16]);
        Assert.Equal(new[] { 0.125f, 0.0625f, 7f, 0f }, d[16..20]);
    }

    [Fact]
    public void TheBufferGrowsAndAlwaysMatchesItsCapacity()
    {
        var buffer = new PlateBuffer();
        for (int i = 0; i <= PlateBuffer.InitialCapacity; i++)
            buffer.AddText(i, Vector2.One, Vector2.Zero, new Rect2(), Colors.White);

        Assert.Equal(PlateBuffer.InitialCapacity + 1, buffer.Count);
        Assert.Equal(PlateBuffer.InitialCapacity * 2, buffer.Capacity);
        Assert.Equal(buffer.Capacity * PlateBuffer.Stride, buffer.Data.Length);
        Assert.Equal(PlateBuffer.InitialCapacity, buffer.Data[PlateBuffer.InitialCapacity * PlateBuffer.Stride + 18]);
    }

    [Fact]
    public void ReusedRecordsDoNotKeepStaleValues()
    {
        var buffer = new PlateBuffer();
        buffer.AddText(3, Vector2.One, Vector2.One, new Rect2(1f, 1f, 1f, 1f), Colors.White);
        buffer.Clear();

        buffer.AddText(0, Vector2.Zero, Vector2.Zero, new Rect2(), new Color(0f, 0f, 0f, 0f));

        Assert.All(buffer.Data.Slice(0, PlateBuffer.Stride).ToArray(), v => Assert.Equal(0f, v));
    }
}
