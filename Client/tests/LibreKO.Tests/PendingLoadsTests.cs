using System.Collections.Generic;
using Xunit;

namespace LibreKO.Tests;

public class PendingLoadsTests
{
    private static PendingLoads With(params string[] keys)
    {
        var pending = new PendingLoads();
        foreach (var key in keys) pending.Add(key);
        return pending;
    }

    [Fact]
    public void OnlyFinishedLoadsAreTaken()
    {
        var pending = With("tree", "house", "rock");
        var taken = new List<string>();

        bool took = pending.TakeFinished(key => key != "house", taken.Add, () => false);

        Assert.True(took);
        Assert.Equal(new[] { "rock", "tree" }, taken);
        Assert.Equal(1, pending.Count);
    }

    [Fact]
    public void NothingFinishedTakesNothing()
    {
        var pending = With("tree", "house");

        bool took = pending.TakeFinished(_ => false, _ => Assert.Fail("taken while still loading"), () => false);

        Assert.False(took);
        Assert.Equal(2, pending.Count);
    }

    [Fact]
    public void TheBudgetStopsAfterTheLoadThatSpentIt()
    {
        var pending = With("a", "b", "c", "d");
        var taken = new List<string>();

        pending.TakeFinished(_ => true, taken.Add, () => taken.Count >= 2);

        Assert.Equal(2, taken.Count);
        Assert.Equal(2, pending.Count);
    }

    [Fact]
    public void AnAbandonedBuildStillCollectsEveryRequestExactlyOnce()
    {
        var pending = With("a", "b", "c", "d", "e");
        var placed = new List<string>();
        var finishedAt = new Dictionary<string, int> { ["a"] = 0, ["b"] = 1, ["c"] = 3, ["d"] = 3, ["e"] = 6 };
        int frame = 0;

        pending.TakeFinished(key => finishedAt[key] <= frame, placed.Add, () => placed.Count >= 1);
        var collected = new List<string>();
        while (pending.Count > 0)
        {
            frame++;
            pending.TakeFinished(key => finishedAt[key] <= frame, collected.Add, () => false);
        }

        Assert.Equal(new[] { "a" }, placed);
        Assert.Equal(new[] { "b", "d", "c", "e" }, collected);
    }
}
