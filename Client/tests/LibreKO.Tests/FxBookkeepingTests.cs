using Godot;
using Xunit;

namespace LibreKO.Tests;

public class FxBookkeepingTests
{
    private sealed class Slot : IFxTickSlot
    {
        public int TickSlot { get; set; } = -1;
    }

    [Fact]
    public void IdenticalImpactsInOneCellMergeWithinTheWindow()
    {
        var merger = new FxImpactMerger();
        var at = new Vector3(10.2f, 1f, 4.1f);

        Assert.True(merger.Admit("damage0_1", at, 0.0));
        Assert.False(merger.Admit("damage0_1", at + new Vector3(0.5f, 0f, 0.5f), 0.05));
        Assert.True(merger.Admit("fire_sword_target0_1", at, 0.05));
        Assert.True(merger.Admit("damage0_1", at + new Vector3(FxImpactMerger.CellSize * 2f, 0f, 0f), 0.05));
        Assert.True(merger.Admit("damage0_1", at, FxImpactMerger.WindowSeconds));
    }

    [Fact]
    public void ARejectedImpactDoesNotExtendTheWindow()
    {
        var merger = new FxImpactMerger();
        var at = Vector3.Zero;

        Assert.True(merger.Admit("hit", at, 0.0));
        Assert.False(merger.Admit("hit", at, 0.06));
        Assert.True(merger.Admit("hit", at, 0.11));
    }

    [Fact]
    public void MergerKeepsWorkingPastItsPruneLimit()
    {
        var merger = new FxImpactMerger();
        for (int i = 0; i <= FxImpactMerger.PruneAbove + 1; i++)
            Assert.True(merger.Admit("hit", new Vector3(i * FxImpactMerger.CellSize, 0f, 0f), i * 0.01));

        Assert.False(merger.Admit("hit", new Vector3((FxImpactMerger.PruneAbove + 1) * FxImpactMerger.CellSize, 0f, 0f),
            (FxImpactMerger.PruneAbove + 1) * 0.01 + 0.01));
    }

    [Fact]
    public void AGrantedCastKeepsItsGradeForItsLaterPhases()
    {
        var grades = new FxCastGrades();
        grades.Remember(caster: 7, skill: 101, FxGrade.Lite, now: 0.0);

        Assert.True(grades.TryRecall(7, 101, 1.0, out var grade));
        Assert.Equal(FxGrade.Lite, grade);
        Assert.False(grades.TryRecall(7, 102, 1.0, out _));
        Assert.False(grades.TryRecall(8, 101, 1.0, out _));
    }

    [Fact]
    public void ASkippedCastIsDecidedAgainByItsLaterPhases()
    {
        var grades = new FxCastGrades();
        grades.Remember(caster: 7, skill: 101, FxGrade.Skip, now: 0.0);

        Assert.False(grades.TryRecall(7, 101, 0.1, out _));
        Assert.Equal(0, grades.Count);
    }

    [Fact]
    public void ACastGradeEndsWithTheCastOrAfterTheHold()
    {
        var grades = new FxCastGrades();
        grades.Remember(caster: 7, skill: 101, FxGrade.Full, now: 0.0);
        grades.Remember(caster: 9, skill: 101, FxGrade.Full, now: 0.0);

        grades.Forget(7, 101);
        Assert.False(grades.TryRecall(7, 101, 0.1, out _));
        Assert.False(grades.TryRecall(9, 101, FxCastGrades.HoldSeconds, out _));
    }

    [Fact]
    public void CastGradesDropExpiredCastsPastTheirPruneLimit()
    {
        var grades = new FxCastGrades();
        for (int i = 0; i <= FxCastGrades.PruneAbove; i++)
            grades.Remember(caster: i, skill: 1, FxGrade.Full, now: 0.0);

        grades.Remember(caster: -1, skill: 1, FxGrade.Full, now: FxCastGrades.HoldSeconds);

        Assert.Equal(1, grades.Count);
        Assert.True(grades.TryRecall(-1, 1, FxCastGrades.HoldSeconds, out _));
    }

    [Fact]
    public void PoolHandsBackTheLastReturnedTreeOfTheSameKey()
    {
        var pool = new FxPool<string, object>(perKey: 4, total: 16);
        var first = new object();
        var second = new object();

        Assert.False(pool.TryTake("a", out _));
        Assert.Null(pool.Return("a", first));
        Assert.Null(pool.Return("a", second));

        Assert.False(pool.TryTake("b", out _));
        Assert.True(pool.TryTake("a", out var taken));
        Assert.Same(second, taken);
        Assert.Equal(1, pool.Count);
    }

    [Fact]
    public void PoolRefusesTreesBeyondItsPerKeyLimit()
    {
        var pool = new FxPool<string, object>(perKey: 1, total: 16);
        var kept = new object();
        var extra = new object();

        Assert.Null(pool.Return("a", kept));
        Assert.Same(extra, pool.Return("a", extra));
        Assert.Equal(1, pool.Count);
    }

    [Fact]
    public void PoolEvictsTheLeastRecentlyUsedKeyWhenFull()
    {
        var pool = new FxPool<string, object>(perKey: 4, total: 2);
        var old = new object();
        var recent = new object();
        var newest = new object();

        pool.Return("old", old);
        pool.Return("recent", recent);
        pool.TryTake("old", out _);
        pool.Return("old", old);

        Assert.Same(recent, pool.Return("newest", newest));
        Assert.Equal(2, pool.Count);
        Assert.Equal(2, pool.Drain().Count);
        Assert.Equal(0, pool.Count);
    }

    [Fact]
    public void TickListSkipsRemovedItemsUntilCompacted()
    {
        var list = new FxTickList<Slot>();
        var a = new Slot();
        var b = new Slot();
        var c = new Slot();
        list.Add(a);
        list.Add(b);
        list.Add(c);
        list.Add(b);

        list.Remove(b);
        Assert.Equal(3, list.Count);
        Assert.Null(list[1]);
        Assert.Equal(-1, b.TickSlot);

        list.Compact();
        Assert.Equal(2, list.Count);
        Assert.Same(c, list[1]);
        Assert.Equal(1, c.TickSlot);

        list.Remove(b);
        list.Clear();
        Assert.Equal(0, list.Count);
        Assert.Equal(-1, a.TickSlot);
    }

    [Fact]
    public void NearestKeepsForcedEntriesAndTheClosestOthers()
    {
        var distances = new[] { 400f, -1f, 25f, 100f, 9f, float.PositiveInfinity };
        var chosen = new bool[distances.Length];

        int picked = FxNearest.Select(distances, limit: 2, maxDistanceSq: 200f, chosen);

        Assert.Equal(2, picked);
        Assert.Equal(new[] { false, true, true, false, true, false }, chosen);
    }

    [Fact]
    public void NearestNeverPicksUnreachableEntries()
    {
        var distances = new[] { float.PositiveInfinity, 50f };
        var chosen = new bool[distances.Length];

        FxNearest.Select(distances, limit: 4, float.PositiveInfinity, chosen);

        Assert.Equal(new[] { false, true }, chosen);
    }

    [Fact]
    public void FloaterFontsSnapToAFewSizesAndScaleTheRest()
    {
        int near = FloaterFont.Bucketed(26, 1f, 1f, out float nearFit);
        int mid = FloaterFont.Bucketed(26, 1f, 0.9f, out float midFit);
        int far = FloaterFont.Bucketed(26, 1f, 0.62f, out float farFit);
        int alsoMid = FloaterFont.Bucketed(26, 1f, 0.83f, out _);

        Assert.Equal(26, near);
        Assert.Equal(1f, nearFit);
        Assert.Equal(near, mid);
        Assert.Equal(23f / 26f, midFit, 4);
        Assert.Equal(Mathf.RoundToInt(26 * 0.66f), far);
        Assert.True(farFit < 1f);
        Assert.Equal(near, alsoMid);

        var sizes = new System.Collections.Generic.HashSet<int>();
        for (float f = 0.62f; f <= 1f; f += 0.01f) sizes.Add(FloaterFont.Bucketed(26, 1f, f, out _));
        Assert.True(sizes.Count <= 3);
    }

    [Fact]
    public void FloaterFontsNeverDropBelowTheMinimum()
    {
        Assert.Equal(FloaterFont.MinSize, FloaterFont.Bucketed(4, 1f, 0.62f, out float fit));
        Assert.Equal(1f, fit);
    }
}
