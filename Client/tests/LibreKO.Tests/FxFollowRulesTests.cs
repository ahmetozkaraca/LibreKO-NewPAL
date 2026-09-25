using System.Collections.Generic;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class FxFollowRulesTests
{
    private sealed class Anchor
    {
    }

    private sealed class Effect
    {
    }

    [Fact]
    public void ReleasingAnAnchorTakesOnlyTheEffectsPinnedToIt()
    {
        var index = new FxAnchorIndex<Anchor, Effect>();
        var shelved = new Anchor();
        var other = new Anchor();
        var impact = new Effect();
        var aura = new Effect();
        var elsewhere = new Effect();
        index.Add(shelved, impact);
        index.Add(shelved, aura);
        index.Add(other, elsewhere);

        var taken = new List<Effect>();
        index.Take(shelved, taken);

        Assert.Equal(new[] { impact, aura }, taken);
        taken.Clear();
        index.Take(shelved, taken);
        Assert.Empty(taken);
        index.Take(other, taken);
        Assert.Equal(new[] { elsewhere }, taken);
    }

    [Fact]
    public void AnEffectThatEndedOrMovedIsNotTakenWithItsOldAnchor()
    {
        var index = new FxAnchorIndex<Anchor, Effect>();
        var anchor = new Anchor();
        var ended = new Effect();
        var live = new Effect();
        index.Add(anchor, ended);
        index.Add(anchor, live);
        index.Remove(anchor, ended);
        index.Remove(new Anchor(), live);

        var taken = new List<Effect>();
        index.Take(anchor, taken);

        Assert.Equal(new[] { live }, taken);
    }

    [Fact]
    public void AnAnchorCanBeReusedAfterItsEffectsWereTaken()
    {
        var index = new FxAnchorIndex<Anchor, Effect>();
        var anchor = new Anchor();
        index.Add(anchor, new Effect());
        index.Take(anchor, new List<Effect>());
        var next = new Effect();
        index.Add(anchor, next);
        index.Clear();

        var taken = new List<Effect>();
        index.Take(anchor, taken);

        Assert.Empty(taken);
    }

    [Fact]
    public void TheFrameCacheOnlyHoldsValuesWhileItsFrameIsOpen()
    {
        var cache = new FxFrameCache<Anchor, int>(ReferenceEqualityComparer.Instance);
        var node = new Anchor();

        cache.Store(node, 1);
        Assert.False(cache.TryGet(node, out _));

        cache.Begin();
        cache.Store(node, 2);
        Assert.True(cache.TryGet(node, out int value));
        Assert.Equal(2, value);

        cache.End();
        Assert.False(cache.TryGet(node, out _));
        cache.Store(node, 3);
        cache.Begin();
        Assert.False(cache.TryGet(node, out _));
    }

    [Fact]
    public void AFrameStampIsFreshOnlyInsideTheFrameThatWroteIt()
    {
        var frame = new FxFrameStamp();
        int outside = frame.Stamp;
        Assert.False(frame.Fresh(outside));

        frame.Begin();
        Assert.False(frame.Fresh(outside));
        int stamped = frame.Stamp;
        Assert.True(frame.Fresh(stamped));
        Assert.False(frame.Fresh(FxFrameStamp.Never));

        frame.End();
        Assert.False(frame.Fresh(stamped));
        int afterEnd = frame.Stamp;
        frame.Begin();
        Assert.False(frame.Fresh(stamped));
        Assert.False(frame.Fresh(afterEnd));
    }

    [Fact]
    public void InvalidatingAFrameStaleStampsWrittenEarlierInIt()
    {
        var frame = new FxFrameStamp();
        frame.Begin();
        int before = frame.Stamp;

        frame.Invalidate();

        Assert.False(frame.Fresh(before));
        Assert.True(frame.Fresh(frame.Stamp));
    }

    [Fact]
    public void ANewLinkReadsItsTransformEveryFrameUntilItSettlesStill()
    {
        var watch = new FxLocalWatch();
        var rest = new Transform3D(Basis.Identity, Vector3.Up);
        watch.Start(rest, moving: false);

        Assert.True(watch.ReadsEveryFrame);
        Assert.Equal(rest, watch.Seen(rest));
        watch.Settle(rest);

        Assert.False(watch.ReadsEveryFrame);
        Assert.Equal(rest, watch.Local);
    }

    [Fact]
    public void ALinkSeenMovingKeepsReadingItsTransform()
    {
        var watch = new FxLocalWatch();
        var rest = Transform3D.Identity;
        var moved = new Transform3D(Basis.Identity, Vector3.Right);
        watch.Start(rest, moving: false);

        Assert.Equal(moved, watch.Seen(moved));
        watch.Settle(moved);

        Assert.True(watch.Moving);
        Assert.True(watch.ReadsEveryFrame);
    }

    [Fact]
    public void ASettledLinkThatChangesAtACheckStartsReadingEveryFrame()
    {
        var watch = new FxLocalWatch();
        var rest = Transform3D.Identity;
        watch.Start(rest, moving: false);
        watch.Settle(rest);

        watch.Settle(new Transform3D(Basis.Identity, Vector3.Forward));

        Assert.True(watch.ReadsEveryFrame);
    }

    [Fact]
    public void ALinkKnownToMoveNeverSettles()
    {
        var watch = new FxLocalWatch();
        watch.Start(Transform3D.Identity, moving: true);
        watch.Settle(Transform3D.Identity);

        Assert.True(watch.ReadsEveryFrame);
    }
}
