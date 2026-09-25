using Godot;
using Xunit;

namespace LibreKO.Tests;

public class BlipPackerTests
{
    [Fact]
    public void ADiscIsAScaledQuadAtItsCentreWithItsShape()
    {
        var packer = new BlipPacker();

        packer.AddDisc(new Vector2(40f, 25f), 3f, Colors.Red, 1.2f);

        var b = packer.Buffer;
        float extent = 3f + 1.2f + 1f;
        Assert.Equal(1, packer.Count);
        Assert.Equal(extent * 2f, b[0], 4);
        Assert.Equal(0f, b[1]);
        Assert.Equal(40f, b[3]);
        Assert.Equal(0f, b[4]);
        Assert.Equal(extent * 2f, b[5], 4);
        Assert.Equal(25f, b[7]);
        Assert.Equal(new[] { 1f, 0f, 0f, 1f }, b.Slice(8, 4).ToArray());
        Assert.Equal(new[] { 3f, 1.2f, 0f, extent }, b.Slice(12, 4).ToArray());
    }

    [Fact]
    public void ARingCarriesItsWidthAndNoOutline()
    {
        var packer = new BlipPacker();

        packer.AddRing(Vector2.Zero, 5f, Colors.White, 2f);

        Assert.Equal(new[] { 5f, 0f, 2f, 7f }, packer.Buffer.Slice(12, 4).ToArray());
    }

    [Fact]
    public void TheBufferAlwaysCoversTheWholeCapacity()
    {
        var packer = new BlipPacker();
        for (int i = 0; i < BlipPacker.InitialCapacity + 1; i++)
            packer.AddDisc(new Vector2(i, 0f), 1f, Colors.Red, 0f);

        Assert.Equal(BlipPacker.InitialCapacity * 2, packer.Capacity);
        Assert.Equal(packer.Capacity * BlipPacker.FloatsPerBlip, packer.Buffer.Length);
        Assert.Equal(BlipPacker.InitialCapacity, packer.Buffer[BlipPacker.InitialCapacity * BlipPacker.FloatsPerBlip + 3]);
    }

    [Fact]
    public void ClearingKeepsTheCapacity()
    {
        var packer = new BlipPacker();
        for (int i = 0; i < BlipPacker.InitialCapacity + 1; i++)
            packer.AddDisc(Vector2.Zero, 1f, Colors.Red, 0f);

        packer.Clear();
        packer.AddDisc(Vector2.One, 1f, Colors.Blue, 0f);

        Assert.Equal(1, packer.Count);
        Assert.Equal(BlipPacker.InitialCapacity * 2, packer.Capacity);
        Assert.Equal(1f, packer.Buffer[3]);
    }
}
