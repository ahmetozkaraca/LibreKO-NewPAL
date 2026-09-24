using System.Collections.Generic;
using System.Linq;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class CapeBudgetTests
{
    private static bool[] Choose(params ClothCandidate[] candidates)
    {
        var simulate = new bool[candidates.Length];
        CapeBudget.Choose(candidates, simulate, new List<int>());
        return simulate;
    }

    private static ClothCandidate At(float distance, bool eligible = true, bool active = false) =>
        new(distance * distance, eligible, active);

    [Fact]
    public void OnlyTheNearestCapesAreSimulated()
    {
        var candidates = Enumerable.Range(1, CapeBudget.MaxSimulated + 3)
            .Select(i => At(i))
            .Reverse()
            .ToArray();

        var simulate = Choose(candidates);

        Assert.Equal(CapeBudget.MaxSimulated, simulate.Count(s => s));
        Assert.False(simulate[0]);
        Assert.True(simulate[^1]);
    }

    [Fact]
    public void CapesBeyondTheRangeFreeze()
    {
        var simulate = Choose(At(CapeBudget.Range - 1f), At(CapeBudget.Range + 1f));

        Assert.Equal(new[] { true, false }, simulate);
    }

    [Fact]
    public void HiddenOrOffScreenCapesFreeze()
    {
        var simulate = Choose(At(2f, eligible: false), At(5f));

        Assert.Equal(new[] { false, true }, simulate);
    }

    [Fact]
    public void ASimulatedCapeKeepsRunningJustPastTheRange()
    {
        float edge = CapeBudget.Range + CapeBudget.RangeHysteresis * 0.5f;

        var simulate = Choose(At(edge, active: true), At(edge));

        Assert.Equal(new[] { true, false }, simulate);
    }

    [Fact]
    public void ARunningCapeIsNotBumpedByOneBarelyCloser()
    {
        var candidates = Enumerable.Range(1, CapeBudget.MaxSimulated - 1).Select(i => At(i)).ToList();
        candidates.Add(At(15f, active: true));
        candidates.Add(At(14.5f));

        var simulate = Choose(candidates.ToArray());

        Assert.True(simulate[^2]);
        Assert.False(simulate[^1]);
    }
}
