using System.Text;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class KoObjectsParseTests
{
    [Fact]
    public void PlacementsReadNamesTransformsAndEvents()
    {
        const string json = "[{\"name\":\"obj_a\",\"p\":[1.5,2,3],\"r\":[0,0.5,0,1],\"s\":[1,1,2]},"
                            + "{\"name\":\"obj_gate\",\"p\":[4,5,6],\"r\":[0,0,0,1],\"s\":[1,1,1],"
                            + "\"e\":4014,\"et\":5,\"b\":1,\"n\":211}]";

        var objs = KoObjects.Parse(Encoding.UTF8.GetBytes(json))!;
        var items = objs.Items;

        Assert.Equal(2, items.Length);
        Assert.Equal("obj_a", items[0].Name);
        Assert.Equal(new Vector3(1.5f, 2f, 3f), items[0].KoPos);
        Assert.Equal(new Quaternion(0f, 0.5f, 0f, 1f), items[0].Rot);
        Assert.Equal(new Vector3(1f, 1f, 2f), items[0].Scale);
        Assert.Equal(0, items[0].EventId);
        Assert.Equal((4014, 5, 1, 211), (items[1].EventId, items[1].EventType, items[1].Belong, items[1].NpcId));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    public void AnythingButAnArrayIsRejected(string json)
    {
        Assert.Null(KoObjects.Parse(Encoding.UTF8.GetBytes(json)));
    }
}
