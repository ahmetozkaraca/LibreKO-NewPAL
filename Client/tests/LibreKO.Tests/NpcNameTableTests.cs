using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class NpcNameTableTests
{
    private const string Names = """
        { "npcs": { "19100": "Gatekeeper Brannoc" }, "monsters": { "16101": "Meadow Hare", "16102": "" } }
        """;

    [Fact]
    public void NamesAreLookedUpOnTheirOwnSide()
    {
        var table = NpcNameTable.Parse(Names);

        Assert.True(table.TryGet(19100, isMonster: false, out var npc));
        Assert.Equal("Gatekeeper Brannoc", npc);
        Assert.True(table.TryGet(16101, isMonster: true, out var monster));
        Assert.Equal("Meadow Hare", monster);
        Assert.False(table.TryGet(19100, isMonster: true, out _));
        Assert.False(table.TryGet(16101, isMonster: false, out _));
    }

    [Fact]
    public void AnEmptyNameCountsAsMissing()
    {
        Assert.False(NpcNameTable.Parse(Names).TryGet(16102, isMonster: true, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{ \"npcs\": [] }")]
    public void ABrokenFileYieldsNoNames(string json)
    {
        Assert.False(NpcNameTable.Parse(json).TryGet(19100, isMonster: false, out _));
    }
}
