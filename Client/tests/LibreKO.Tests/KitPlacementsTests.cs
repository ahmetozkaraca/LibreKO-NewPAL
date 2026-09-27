using System.Text;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class KitPlacementsTests
{
    private const string City = "{\"version\":1,\"pieces\":[\"village/Wall_Plaster_Straight\",\"nature/Pine_1\"],"
                                + "\"items\":[[0,512.5,30.25,480,1.5708,[1,1,1],2],"
                                + "[1,300,0.1,700,-0.5,[1.2,1.3,1.2],1],"
                                + "[1,301,0,701,0,[0.8,0.8,0.8],5]],"
                                + "\"lights\":[[510,32.5,470]]}";

    private static KitPlacements Parse(string json) => KitPlacements.Parse(Encoding.UTF8.GetBytes(json))!;

    [Fact]
    public void CityReadsPiecesTransformsAndLights()
    {
        var city = Parse(City);

        Assert.Equal(new[] { "village/Wall_Plaster_Straight", "nature/Pine_1" }, city.Pieces);
        Assert.Equal(3, city.Items.Length);
        var wall = city.Items[0];
        Assert.Equal(new Vector3(512.5f, 30.25f, 480f), wall.Pos);
        Assert.Equal(1.5708f, wall.Yaw);
        Assert.Equal(Vector3.One, wall.Scale);
        Assert.Equal(new Vector3(1.2f, 1.3f, 1.2f), city.Items[1].Scale);
        Assert.Equal(new[] { new Vector3(510f, 32.5f, 470f) }, city.Lights);
    }

    [Fact]
    public void FlagsChooseGroundingAndSceneryClass()
    {
        var city = Parse(City);

        Assert.False(city.Items[0].Grounded);
        Assert.Equal(SceneryBuilder.SceneryClass.Structure, city.Items[0].Class);
        Assert.True(city.Items[1].Grounded);
        Assert.Equal(SceneryBuilder.SceneryClass.Prop, city.Items[1].Class);
        Assert.True(city.Items[2].Grounded);
        Assert.Equal(SceneryBuilder.SceneryClass.Detail, city.Items[2].Class);
    }

    [Fact]
    public void YawIsAPlacementRotationAboutUp()
    {
        var p = Parse(City).Items[1];

        var expected = new Quaternion(0f, Mathf.Sin(-0.25f), 0f, Mathf.Cos(-0.25f));
        Assert.True(p.Rotation.IsEqualApprox(expected));
    }

    [Fact]
    public void PiecesResolveToKitGltfFiles()
    {
        var city = Parse(City);
        string key = city.KeyOf(city.Items[1]);

        Assert.True(KitModels.IsKit(key));
        Assert.False(KitModels.IsKit("cf_tree_oak_a"));
        Assert.Equal("res://assets/original/kits/nature/Pine_1.gltf", KitModels.PathOf(key));
    }

    [Fact]
    public void LightsBecomeLitLanternEffects()
    {
        var lanterns = Parse(City).LanternPlacements();

        var lantern = Assert.Single(lanterns);
        Assert.Equal(KitPlacements.LanternFx, lantern.Fx);
        Assert.Equal(new Vector3(510f, 32.5f, 470f), lantern.KoPos);
        Assert.Equal(KitPlacements.LanternScale, lantern.Scale);
        Assert.True(FxLampLight.IsLamp(lantern.Fx));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("{\"pieces\":[\"a\"],\"items\":[[1,0,0,0,0,[1,1,1],0]]}")]
    [InlineData("{\"pieces\":[\"a\"],\"items\":[[0,0,0,0,0,[1,1],0]]}")]
    [InlineData("{\"pieces\":[\"a\"],\"items\":[[0,0,0,0,0,[1,1,1]]]}")]
    public void MalformedCitiesAreRejected(string json)
    {
        Assert.Null(KitPlacements.Parse(Encoding.UTF8.GetBytes(json)));
    }
}
