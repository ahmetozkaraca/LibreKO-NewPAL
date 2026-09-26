using System.Text;
using Xunit;

namespace LibreKO.Tests;

public class GroundLayerTests
{
    [Fact]
    public void LayersReadTextureNamesAndScalesInOrder()
    {
        const string json = "{\"version\":1,\"layers\":[{\"texture\":\"grass\",\"scale\":8.0,\"color\":[1,2,3]},"
                            + "{\"texture\":\"rock\",\"scale\":12.5}]}";

        var layers = KoGroundTex.ParseLayers(Encoding.UTF8.GetBytes(json))!;

        Assert.Equal(new[] { new KoGroundTex.Layer("grass", 8f), new KoGroundTex.Layer("rock", 12.5f) }, layers);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("{\"layers\":[]}")]
    [InlineData("{\"layers\":[{\"texture\":\"grass\",\"scale\":0}]}")]
    [InlineData("{\"layers\":[{\"texture\":\"\",\"scale\":4}]}")]
    public void MalformedOrEmptyLayerListsAreRejected(string json)
    {
        Assert.Null(KoGroundTex.ParseLayers(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void MoreLayersThanTheShaderHoldsAreRejected()
    {
        var entries = new string[KoGroundTex.MaxLayers + 1];
        for (int i = 0; i < entries.Length; i++) entries[i] = $"{{\"texture\":\"t{i}\",\"scale\":4}}";

        var json = "{\"layers\":[" + string.Join(",", entries) + "]}";

        Assert.Null(KoGroundTex.ParseLayers(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void ScalesArePaddedToTheShaderArrayLength()
    {
        var padded = KoGroundTex.PaddedScales(new[] { 6f, 10f });

        Assert.Equal(KoGroundTex.MaxLayers, padded.Length);
        Assert.Equal(6f, padded[0]);
        Assert.Equal(10f, padded[1]);
        Assert.All(padded[2..], s => Assert.True(s > 0f));
    }
}
