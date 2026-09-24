using Xunit;

namespace LibreKO.Tests;

public class GroundTextureMipTests
{
    [Fact]
    public void TheChainRunsDownToOnePixel()
    {
        Assert.Equal((4 * 4 + 2 * 2 + 1) * 4, KoGroundTex.MipChainBytes(4));
        Assert.Equal(4, KoGroundTex.MipChainBytes(1));
    }

    [Fact]
    public void EachLevelAveragesFourTexelsWithRounding()
    {
        byte[] atlas =
        {
            10, 0, 255, 255,  11, 0, 255, 255,
            12, 1, 0, 255,    14, 2, 0, 255,
        };

        var chain = KoGroundTex.MipChain(atlas, 0, 2);

        Assert.Equal(atlas, chain[..16]);
        Assert.Equal(new byte[] { 12, 1, 128, 255 }, chain[16..]);
    }

    [Fact]
    public void LayersAreReadFromTheirOwnSlice()
    {
        var atlas = new byte[2 * 2 * 4 * 2];
        for (int i = 16; i < atlas.Length; i++) atlas[i] = 200;

        var chain = KoGroundTex.MipChain(atlas, 16, 2);

        Assert.All(chain, b => Assert.Equal(200, b));
    }

    [Theory]
    [InlineData(128, true)]
    [InlineData(1, true)]
    [InlineData(96, false)]
    [InlineData(0, false)]
    public void OnlyPowerOfTwoTilesArePremipped(int size, bool expected)
    {
        Assert.Equal(expected, KoGroundTex.IsPowerOfTwo(size));
    }
}
