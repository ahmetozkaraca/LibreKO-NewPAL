using System.Linq;
using Godot;
using LibreKO.Crowd;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class TopKTests
{
    private static bool[] Pick(int k, params float[] keys)
    {
        var top = new TopK();
        top.Reset(keys.Length);
        for (int i = 0; i < keys.Length; i++) top.Offer(i, keys[i]);
        var chosen = new bool[keys.Length];
        top.Select(k, chosen);
        return chosen;
    }

    [Fact]
    public void TheSmallestKeysAreChosen()
    {
        Assert.Equal(new[] { false, true, true, false, true }, Pick(3, 9f, 1f, 3f, 7f, 2f));
    }

    [Fact]
    public void TiesPreferTheEarlierCandidate()
    {
        Assert.Equal(new[] { true, false, true }, Pick(2, 5f, 5f, 1f));
    }

    [Fact]
    public void AQuotaAboveTheCandidateCountTakesEveryone()
    {
        Assert.All(Pick(10, 4f, 2f), Assert.True);
        Assert.All(Pick(0, 4f, 2f), Assert.False);
    }

    [Fact]
    public void OnlyOfferedCandidatesAreChosen()
    {
        var top = new TopK();
        top.Reset(4);
        top.Offer(3, 1f);
        top.Offer(1, 2f);
        var chosen = new bool[4];

        Assert.Equal(2, top.Select(3, chosen));
        Assert.Equal(new[] { false, true, false, true }, chosen);
    }

    [Fact]
    public void ItMatchesAFullSortOnALargeSet()
    {
        var keys = Enumerable.Range(0, 500).Select(i => (float)((i * 7919) % 500)).ToArray();

        var chosen = Pick(40, keys);

        var expected = keys.Select((k, i) => (k, i)).OrderBy(p => p.k).ThenBy(p => p.i).Take(40).Select(p => p.i).ToHashSet();
        Assert.Equal(expected.OrderBy(i => i), Enumerable.Range(0, keys.Length).Where(i => chosen[i]));
    }
}

public class FrameWorkTests
{
    [Fact]
    public void TheBudgetIsAShareOfTheTargetFrame()
    {
        const double frameMs = 1000.0 / 60.0;

        Assert.Equal(frameMs * FrameWork.ShareOfFrame, FrameWork.BudgetMs(frameMs, 0), 6);
    }

    [Fact]
    public void AFastTargetStillGetsTheFloorAndABacklogGrowsItToTheCap()
    {
        Assert.Equal(FrameWork.MinMs, FrameWork.BudgetMs(1.0, 0));
        Assert.True(FrameWork.BudgetMs(1.0, FrameWork.BacklogStart + 50) > FrameWork.MinMs);
        Assert.Equal(FrameWork.MaxMs, FrameWork.BudgetMs(1.0, 100_000));
    }

    [Fact]
    public void SpendingIsSharedWithinAFrameAndResetsOnTheNext()
    {
        var work = new FrameWork();
        work.Retarget(10.0);
        work.BeginFrame(0);
        double full = work.Remaining;

        work.Spend(full / 2);
        Assert.Equal(full / 2, work.Remaining, 6);
        work.Spend(full);
        Assert.Equal(0, work.Remaining);

        work.BeginFrame(0);
        Assert.Equal(full, work.Remaining, 6);
    }

    [Fact]
    public void ANonPositiveTargetKeepsThePreviousOne()
    {
        var work = new FrameWork();
        work.Retarget(8.0);
        work.Retarget(0);

        Assert.Equal(8.0, work.FrameMs);
    }
}

public class CrowdBoundsTests
{
    [Fact]
    public void AnEmptyBucketHasNoBounds()
    {
        Assert.True(new CrowdBounds().Empty);
    }

    [Fact]
    public void MembersGrowTheBoxByTheirReach()
    {
        var bounds = new CrowdBounds();
        bounds.Add(new Vector3(0, 0, 0), 1f);
        bounds.Add(new Vector3(10, 2, -4), 2f);

        Assert.False(bounds.Empty);
        Assert.Equal(new Aabb(new Vector3(-1, -1, -6), new Vector3(13, 5, 7)), bounds.Tight);
        Assert.True(bounds.Padded.Encloses(bounds.Tight));
    }

    [Fact]
    public void ASetBoxIsKeptWhileItStillFitsTheMembers()
    {
        var bounds = new CrowdBounds();
        bounds.Add(Vector3.Zero, 1f);
        var set = bounds.Padded;

        var moved = new CrowdBounds();
        moved.Add(new Vector3(CrowdBounds.Pad / 2, 0, 0), 1f);

        Assert.False(CrowdBounds.NeedsUpdate(set, moved.Tight));
    }

    [Fact]
    public void TheBoxIsRefitWhenAMemberLeavesItOrItIsFarTooLarge()
    {
        var bounds = new CrowdBounds();
        bounds.Add(Vector3.Zero, 1f);
        var set = bounds.Padded;

        var escaped = new CrowdBounds();
        escaped.Add(new Vector3(CrowdBounds.Pad * 3, 0, 0), 1f);
        Assert.True(CrowdBounds.NeedsUpdate(set, escaped.Tight));

        var wide = new CrowdBounds();
        wide.Add(Vector3.Zero, 1f);
        wide.Add(new Vector3(CrowdBounds.ShrinkSlack * 3, 0, 0), 1f);
        var shrunk = new CrowdBounds();
        shrunk.Add(Vector3.Zero, 1f);
        Assert.True(CrowdBounds.NeedsUpdate(wide.Padded, shrunk.Tight));
    }

    [Fact]
    public void ANeverSetBoxAlwaysNeedsAFit()
    {
        var bounds = new CrowdBounds();
        bounds.Add(new Vector3(50, 0, 50), 1f);

        Assert.True(CrowdBounds.NeedsUpdate(default, bounds.Tight));
    }
}

public class EntityVisualRulesTests
{
    private const float CullAlpha = 0.05f;
    private const float Range = 100f;

    private static VisualFacts Crowd(bool ready = true, bool parked = false, bool transformed = false,
                                     bool anim = false, float alpha = 1f) =>
        new(EntityVisual.Crowd, ready, parked, transformed, anim, alpha);

    [Fact]
    public void OnlyNodeCharactersAndDetailedRigsUseNodes()
    {
        Assert.True(EntityVisualRules.UsesNodes(EntityVisual.Node));
        Assert.True(EntityVisualRules.UsesNodes(EntityVisual.Detailed));
        Assert.False(EntityVisualRules.UsesNodes(EntityVisual.Crowd));
    }

    [Fact]
    public void TieringSkipsNodeOnlyParkedTransformedAndUnbakedCharacters()
    {
        Assert.True(EntityVisualRules.TierEligible(Crowd()));
        Assert.True(EntityVisualRules.TierEligible(Crowd() with { Visual = EntityVisual.Detailed }));
        Assert.False(EntityVisualRules.TierEligible(Crowd() with { Visual = EntityVisual.Node }));
        Assert.False(EntityVisualRules.TierEligible(Crowd(parked: true)));
        Assert.False(EntityVisualRules.TierEligible(Crowd(transformed: true)));
        Assert.False(EntityVisualRules.TierEligible(Crowd(ready: false)));
    }

    [Fact]
    public void ACrowdCharacterPlaysBakedClipsUntilANodeAnimationTakesOver()
    {
        Assert.True(EntityVisualRules.BakedAnimation(Crowd()));
        Assert.False(EntityVisualRules.BakedAnimation(Crowd(anim: true)));
        Assert.False(EntityVisualRules.BakedAnimation(Crowd() with { Visual = EntityVisual.Detailed }));
        Assert.False(EntityVisualRules.BakedAnimation(Crowd(ready: false)));
    }

    [Fact]
    public void ThePoseIsPackedOnlyForVisibleCharactersInRange()
    {
        const float near = 10f * 10f, far = (Range + 1f) * (Range + 1f), range = Range * Range;

        Assert.True(EntityVisualRules.CrowdPoseShown(Crowd(), CullAlpha, near, range));
        Assert.False(EntityVisualRules.CrowdPoseShown(Crowd(), CullAlpha, far, range));
        Assert.False(EntityVisualRules.CrowdPoseShown(Crowd(alpha: 0.01f), CullAlpha, near, range));
        Assert.False(EntityVisualRules.CrowdPoseShown(Crowd(parked: true), CullAlpha, near, range));
        Assert.False(EntityVisualRules.CrowdPoseShown(Crowd(anim: true), CullAlpha, near, range));
    }
}

public class BodyFlushTests
{
    [Fact]
    public void TinyDriftDoesNotMoveTheNodes()
    {
        Assert.False(BodyFlush.Drifted(0f, 0f));
        Assert.False(BodyFlush.Drifted(BodyFlush.MoveEpsilon * BodyFlush.MoveEpsilon * 0.5f, BodyFlush.TurnEpsilonDegrees * 0.5f));
        Assert.True(BodyFlush.Drifted(BodyFlush.MoveEpsilon * BodyFlush.MoveEpsilon * 2f, 0f));
        Assert.True(BodyFlush.Drifted(0f, BodyFlush.TurnEpsilonDegrees * 2f));
    }

    [Fact]
    public void FullRateRigsFlushEveryFrameAndOthersAtTheThrottledStep()
    {
        Assert.True(BodyFlush.Due(AnimationRate.Full, drifted: true, sinceFlush: 0));
        Assert.False(BodyFlush.Due(AnimationRate.Full, drifted: false, sinceFlush: 10));
        Assert.False(BodyFlush.Due(AnimationRate.OffScreen, drifted: true, sinceFlush: EntityLod.ThrottledStep / 2));
        Assert.True(BodyFlush.Due(AnimationRate.OffScreen, drifted: true, sinceFlush: EntityLod.ThrottledStep));
        Assert.True(BodyFlush.Due(AnimationRate.Throttled, drifted: true, sinceFlush: EntityLod.ThrottledStep * 2));
    }
}

public class RigPoolTests
{
    [Fact]
    public void AShelvedRigWaitsOutItsQuarantine()
    {
        Assert.False(RigPool.Reusable(shelvedAt: 10, now: 12, quarantineSeconds: 8));
        Assert.True(RigPool.Reusable(shelvedAt: 10, now: 18, quarantineSeconds: 8));
        Assert.True(RigPool.Reusable(double.NegativeInfinity, now: 0, quarantineSeconds: 8));
    }
}
