using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LibreKO.Crowd;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class CrowdTieringTests
{
    private readonly TopK _attackers = new();
    private readonly TopK _rest = new();

    private bool[] Choose(int quota, params TierCandidate[] candidates)
    {
        var detailed = new bool[candidates.Length];
        CrowdTiering.Choose(candidates, quota, detailed, _attackers, _rest);
        return detailed;
    }

    private static TierCandidate At(float distance, TierClaim claim = TierClaim.None, bool detailed = false) =>
        new(distance * distance, claim, detailed);

    [Fact]
    public void TheNearestCharactersGetTheDetailedRig()
    {
        var detailed = Choose(2, At(30), At(5), At(50), At(10));

        Assert.Equal(new[] { false, true, false, true }, detailed);
    }

    [Fact]
    public void PinnedCharactersAreDetailedOutsideTheQuota()
    {
        var detailed = Choose(1, At(200, TierClaim.Pinned), At(5), At(6));

        Assert.Equal(new[] { true, true, false }, detailed);
    }

    [Fact]
    public void OnlyTheNearestAttackersAreDetailedOutsideTheQuota()
    {
        var candidates = Enumerable.Range(1, CrowdTiering.MaxAttackers + 5)
            .Select(i => At(i * 10f, TierClaim.Attacker))
            .Append(At(1f))
            .ToArray();

        var detailed = Choose(1, candidates);

        Assert.Equal(CrowdTiering.MaxAttackers + 1, detailed.Count(d => d));
        Assert.All(Enumerable.Range(0, CrowdTiering.MaxAttackers), i => Assert.True(detailed[i]));
        Assert.True(detailed[^1]);
    }

    [Fact]
    public void AttackersBeyondTheCapStillCompeteForTheQuota()
    {
        var candidates = Enumerable.Range(1, CrowdTiering.MaxAttackers + 1)
            .Select(i => At(i, TierClaim.Attacker))
            .Append(At(500f))
            .ToArray();

        var detailed = Choose(1, candidates);

        Assert.True(detailed[CrowdTiering.MaxAttackers]);
        Assert.False(detailed[^1]);
    }

    [Fact]
    public void AnIncumbentKeepsItsSlotAgainstASlightlyNearerNewcomer()
    {
        var detailed = Choose(1, At(10.5f, detailed: true), At(10f));

        Assert.Equal(new[] { true, false }, detailed);
    }

    [Fact]
    public void AnIncumbentLosesItsSlotToAClearlyNearerNewcomer()
    {
        var detailed = Choose(1, At(20f, detailed: true), At(10f));

        Assert.Equal(new[] { false, true }, detailed);
    }

    [Fact]
    public void AFreshlyPromotedCharacterIsNotDemotedStraightAway()
    {
        var detailed = Choose(1, new TierCandidate(40f * 40f, TierClaim.None, Detailed: true, Recent: true), At(5f));

        Assert.Equal(new[] { true, false }, detailed);
    }

    [Fact]
    public void AFreshlyDemotedCharacterWaitsBeforeComingBack()
    {
        var detailed = Choose(1, new TierCandidate(2f * 2f, TierClaim.None, Detailed: false, Recent: true), At(30f));

        Assert.Equal(new[] { false, true }, detailed);
    }

    [Fact]
    public void AnchorSweepsSpreadEvenlyAcrossFrames()
    {
        var ids = Enumerable.Range(9000, 1000).ToArray();
        int most = 0;
        for (ulong frame = 0; frame < CrowdTiering.BodySweepFrames; frame++)
            most = Math.Max(most, ids.Count(id => CrowdTiering.BodySweepDue(id, frame)));

        Assert.True(most <= 1000 / (int)CrowdTiering.BodySweepFrames + 1, $"{most} anchors in one frame");
        Assert.All(ids, id => Assert.Equal(1, Enumerable.Range(0, (int)CrowdTiering.BodySweepFrames)
            .Count(f => CrowdTiering.BodySweepDue(id, (ulong)f))));
    }
}
