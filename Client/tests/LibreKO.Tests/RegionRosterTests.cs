using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class RegionRosterTests
{
    private const int Self = 1;

    private static Dictionary<int, EntitySnapshot> Known(params (int Id, bool IsNpc)[] entities) =>
        entities.ToDictionary(e => e.Id, e => new EntitySnapshot { Id = e.Id, IsNpc = e.IsNpc });

    private static readonly HashSet<int> NoneKept = new();

    [Fact]
    public void OnlyUnknownIdsAreRequestedInListOrderWithoutRepeats()
    {
        var known = Known((5, false), (6, false));

        var roster = RegionRoster.Diff([7, 5, 8, 7, 6], complete: true, known, npcs: false, Self, NoneKept);

        Assert.Equal([7, 8], roster.Request);
    }

    [Fact]
    public void KnownPlayersMissingFromTheListAreDropped()
    {
        var known = Known((Self, false), (5, false), (6, false), (9000, true));

        var roster = RegionRoster.Diff([5], complete: true, known, npcs: false, Self, NoneKept);

        Assert.Equal([6], roster.Drop);
    }

    [Fact]
    public void KnownNpcsMissingFromTheNpcListAreDropped()
    {
        var known = Known((5, false), (9000, true), (9001, true), (9002, true));

        var roster = RegionRoster.Diff([9001], complete: true, known, npcs: true, Self, NoneKept);

        Assert.Equal([9000, 9002], roster.Drop.Order());
        Assert.Empty(roster.Request);
    }

    [Fact]
    public void AnEmptyNpcListDropsEveryNpc()
    {
        var known = Known((9000, true), (9001, true));

        var roster = RegionRoster.Diff([], complete: true, known, npcs: true, Self, NoneKept);

        Assert.Equal([9000, 9001], roster.Drop.Order());
    }

    [Fact]
    public void AKeptDeadNpcThatTheListShowsAliveAgainIsRequested()
    {
        var known = Known((9001, true), (9002, true));

        var roster = RegionRoster.Diff([9001, 9002], complete: true, known, npcs: true, Self, new HashSet<int> { 9001 });

        Assert.Equal([9001], roster.Request);
        Assert.Empty(roster.Drop);
    }

    [Fact]
    public void KeptIdsSurviveAList()
    {
        var known = Known((9000, true), (9001, true));

        var roster = RegionRoster.Diff([], complete: true, known, npcs: true, Self, new HashSet<int> { 9001 });

        Assert.Equal([9000], roster.Drop);
    }

    [Fact]
    public void ATruncatedListDropsNothing()
    {
        var known = Known((5, false), (6, false));

        var roster = RegionRoster.Diff([7], complete: false, known, npcs: false, Self, NoneKept);

        Assert.Empty(roster.Drop);
        Assert.Equal([7], roster.Request);
    }
}
