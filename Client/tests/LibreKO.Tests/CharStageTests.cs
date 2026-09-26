using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class CharStageTests
{
    [Fact]
    public void EachNationStandsInItsOwnCapital()
    {
        Assert.Equal("zone_001", CharStage.For(Nations.Karus).Stem);
        Assert.Equal("zone_002", CharStage.For(Nations.ElMorad).Stem);
    }

    [Theory]
    [InlineData(Nations.Karus)]
    [InlineData(Nations.ElMorad)]
    public void TheCameraStandsCloseAboveTheGroundAndLooksPastTheCharacter(int nation)
    {
        const float groundY = 36f;
        var frame = CharStage.Place(CharStage.For(nation), groundY);

        Assert.Equal(groundY, frame.Stand.Y);
        float distance = frame.Eye.DistanceTo(frame.Stand);
        Assert.InRange(distance, 3f, 6f);
        Assert.InRange(frame.Eye.Y - groundY, 0.5f, 2f);
        var toStand = (frame.Stand - frame.Eye).Normalized();
        var view = (frame.Aim - frame.Eye).Normalized();
        Assert.True(toStand.Dot(view) > 0.8f);
    }

    [Fact]
    public void TheCapitalKeepsLieAheadOfTheCamera()
    {
        var karus = CharStage.Place(CharStage.Karus, 0f);
        var keep = new Godot.Vector3(353.8f, 0f, 353.8f);
        var view = (karus.Aim - karus.Eye) with { Y = 0f };
        var toKeep = (keep - karus.Eye) with { Y = 0f };
        Assert.True(view.Normalized().Dot(toKeep.Normalized()) > 0.95f);
    }
}
