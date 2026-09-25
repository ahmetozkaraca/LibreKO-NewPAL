using Godot;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class EntityLodTests
{
    [Theory]
    [InlineData(10f, AttachmentTier.Full)]
    [InlineData(70f, AttachmentTier.WeaponsOnly)]
    [InlineData(120f, AttachmentTier.Bare)]
    public void TiersFollowDistanceFromAFreshStart(float distance, AttachmentTier expected)
    {
        Assert.Equal(expected, EntityLod.TierFor(distance, AttachmentTier.Full));
    }

    [Fact]
    public void AFullTierHoldsJustPastItsEdge()
    {
        float justPast = EntityLod.FullAttachmentRange + EntityLod.TierHysteresis * 0.5f;

        Assert.Equal(AttachmentTier.Full, EntityLod.TierFor(justPast, AttachmentTier.Full));
        Assert.Equal(AttachmentTier.WeaponsOnly, EntityLod.TierFor(justPast, AttachmentTier.WeaponsOnly));
    }

    [Fact]
    public void AReducedTierComesBackOnlyWellInsideTheEdge()
    {
        float justInside = EntityLod.FullAttachmentRange - EntityLod.TierHysteresis * 0.5f;
        float wellInside = EntityLod.FullAttachmentRange - EntityLod.TierHysteresis * 2f;

        Assert.Equal(AttachmentTier.WeaponsOnly, EntityLod.TierFor(justInside, AttachmentTier.WeaponsOnly));
        Assert.Equal(AttachmentTier.Full, EntityLod.TierFor(wellInside, AttachmentTier.WeaponsOnly));
    }

    [Fact]
    public void WeaponsDropOnlyPastTheWeaponEdgePlusHysteresis()
    {
        float justPast = EntityLod.WeaponRange + EntityLod.TierHysteresis * 0.5f;
        float farPast = EntityLod.WeaponRange + EntityLod.TierHysteresis * 2f;
        float justInside = EntityLod.WeaponRange - EntityLod.TierHysteresis * 0.5f;

        Assert.Equal(AttachmentTier.WeaponsOnly, EntityLod.TierFor(justPast, AttachmentTier.WeaponsOnly));
        Assert.Equal(AttachmentTier.Bare, EntityLod.TierFor(farPast, AttachmentTier.WeaponsOnly));
        Assert.Equal(AttachmentTier.Bare, EntityLod.TierFor(justInside, AttachmentTier.Bare));
    }

    [Fact]
    public void AnimationPausesAtTheRenderDistanceAndResumesInsideIt()
    {
        const float render = 100f;
        float past = render + 1f;
        float between = render - EntityLod.AnimPauseHysteresis * 0.5f;
        float inside = render - EntityLod.AnimPauseHysteresis * 2f;

        Assert.Equal(AnimationRate.Paused, EntityLod.RateFor(past * past, true, render, AnimationRate.Throttled));
        Assert.Equal(AnimationRate.Paused, EntityLod.RateFor(between * between, true, render, AnimationRate.Paused));
        Assert.Equal(AnimationRate.Throttled, EntityLod.RateFor(between * between, true, render, AnimationRate.Throttled));
        Assert.Equal(AnimationRate.Throttled, EntityLod.RateFor(inside * inside, true, render, AnimationRate.Paused));
    }

    [Fact]
    public void ARenderDistanceBelowTheFullRangeStillPausesBeyondIt()
    {
        const float render = 40f;
        float beyond = render + 2f;

        Assert.Equal(AnimationRate.Paused, EntityLod.RateFor(beyond * beyond, true, render, AnimationRate.Full));
    }

    [Fact]
    public void CloseEntitiesAnimateFullyOnlyWhenInView()
    {
        const float near = 10f;

        Assert.Equal(AnimationRate.Full, EntityLod.RateFor(near * near, true, 160f, AnimationRate.Full));
        Assert.Equal(AnimationRate.OffScreen, EntityLod.RateFor(near * near, false, 160f, AnimationRate.Full));
    }

    [Fact]
    public void FarEntitiesOffScreenStopInsteadOfStepping()
    {
        float far = EntityLod.AnimFullRange + 20f;

        Assert.Equal(AnimationRate.OffScreen, EntityLod.RateFor(far * far, false, 160f, AnimationRate.Throttled));
        Assert.Equal(AnimationRate.Throttled, EntityLod.RateFor(far * far, true, 160f, AnimationRate.OffScreen));
    }

    [Fact]
    public void TheViewTestKeepsThingsAheadAndDropsThingsBehind()
    {
        var forward = new Vector3(0f, 0f, -1f);

        Assert.True(EntityLod.InView(new Vector3(0f, 0f, -30f), forward, 1f));
        Assert.True(EntityLod.InView(new Vector3(20f, 0f, -20f), forward, 1f));
        Assert.False(EntityLod.InView(new Vector3(0f, 0f, 30f), forward, 1f));
        Assert.False(EntityLod.InView(new Vector3(30f, 0f, 5f), forward, 1f));
    }

    [Fact]
    public void AWideEntityJustBehindTheCameraCountsAsInView()
    {
        var forward = new Vector3(0f, 0f, -1f);

        Assert.True(EntityLod.InView(new Vector3(0f, 0f, 1f), forward, 2f));
    }

    [Fact]
    public void EverySlotGetsExactlyOnePassPerCycle()
    {
        for (int slot = 0; slot < EntityLod.PassSlots; slot++)
        {
            int passes = 0;
            for (ulong frame = 0; frame < EntityLod.PassSlots; frame++)
                if (EntityLod.PassDue(slot, frame)) passes++;
            Assert.Equal(1, passes);
        }
    }

    [Fact]
    public void NearCrowdCharactersSampleEveryFrameAndFarOnesAtTheThrottledStep()
    {
        float near = EntityLod.AnimFullRange * EntityLod.AnimFullRange;
        float far = near * 4f;

        Assert.True(EntityLod.SampleDue(near, 0));
        Assert.False(EntityLod.SampleDue(far, EntityLod.ThrottledStep / 2));
        Assert.True(EntityLod.SampleDue(far, EntityLod.ThrottledStep));
    }
}
