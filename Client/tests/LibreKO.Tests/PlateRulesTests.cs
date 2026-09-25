using Godot;
using Xunit;

namespace LibreKO.Tests;

public class PlateRulesTests
{
    private static readonly PlateFilter All = new(40f, true, true, true, true);

    [Theory]
    [InlineData(false, false, false, PlateKind.Player)]
    [InlineData(false, true, true, PlateKind.Player)]
    [InlineData(true, true, false, PlateKind.Monster)]
    [InlineData(true, false, true, PlateKind.Monster)]
    [InlineData(true, false, false, PlateKind.Npc)]
    public void EntitiesSortIntoPlateKinds(bool npc, bool monster, bool attackable, PlateKind kind) =>
        Assert.Equal(kind, PlateRules.KindOf(npc, monster, attackable));

    [Fact]
    public void EachKindFollowsItsOwnSwitch()
    {
        foreach (var kind in new[] { PlateKind.Own, PlateKind.Player, PlateKind.Npc, PlateKind.Monster })
        {
            var off = new PlateFilter(40f, kind != PlateKind.Own, kind != PlateKind.Player,
                kind != PlateKind.Npc, kind != PlateKind.Monster);
            Assert.False(PlateRules.ShowsName(kind, true, off));
            Assert.True(PlateRules.ShowsName(kind, true, All));
        }
    }

    [Fact]
    public void FarPlatesStayHidden()
    {
        Assert.True(PlateRules.Near(40f * 40f, All));
        Assert.False(PlateRules.Near(40.1f * 40.1f, All));
        Assert.False(PlateRules.ShowsName(PlateKind.Player, false, All));
    }

    [Fact]
    public void PlatesJustOffScreenAreKeptAndFarOffScreenAreCulled()
    {
        var viewport = new Vector2(1920f, 1080f);

        Assert.True(PlateRules.OnScreen(new Vector2(-PlateRules.CullMarginPx, 500f), viewport));
        Assert.True(PlateRules.OnScreen(viewport, viewport));
        Assert.False(PlateRules.OnScreen(new Vector2(960f, viewport.Y + PlateRules.CullMarginPx + 1f), viewport));
    }

    [Fact]
    public void TitleSitsRightAboveTheNameAndClanAboveTheTitle()
    {
        Assert.Equal(1f, PlateRules.TitleLine(true));
        Assert.Equal(2f, PlateRules.ClanLine(true, true));
        Assert.Equal(1f, PlateRules.ClanLine(false, true));
        Assert.Equal(0f, PlateRules.ClanLine(true, false));
    }

    [Fact]
    public void TheMeshGrowsInPowersOfTwoAndShrinksOnlyWhenMostlyEmpty()
    {
        int initial = PlateBuffer.InitialCapacity;

        Assert.Equal(initial, PlateRules.MeshCapacity(1, 0));
        Assert.Equal(initial * 4, PlateRules.MeshCapacity(initial * 3, initial));
        Assert.Equal(initial * 4, PlateRules.MeshCapacity(initial * 2 + 1, initial * 4));
        Assert.Equal(initial * 4, PlateRules.MeshCapacity(initial * 2, initial * 4));
        Assert.Equal(initial * 2, PlateRules.MeshCapacity(initial, initial * 4));
        Assert.Equal(initial, PlateRules.MeshCapacity(0, initial));
    }

    [Fact]
    public void ACountHoveringAroundAPowerOfTwoDoesNotReallocateTheMesh()
    {
        int initial = PlateBuffer.InitialCapacity;
        int capacity = PlateRules.MeshCapacity(initial * 2 + 1, 0);
        int changes = 0;

        for (int frame = 0; frame < 10; frame++)
        {
            int next = PlateRules.MeshCapacity(frame % 2 == 0 ? initial * 2 : initial * 2 + 1, capacity);
            if (next != capacity) changes++;
            capacity = next;
        }

        Assert.Equal(0, changes);
    }

    [Fact]
    public void AShrunkMeshKeepsHeadroomBeforeGrowingAgain()
    {
        int initial = PlateBuffer.InitialCapacity;
        int shrunk = PlateRules.MeshCapacity(initial, initial * 4);

        Assert.Equal(shrunk, PlateRules.MeshCapacity(initial + 1, shrunk));
    }
}
