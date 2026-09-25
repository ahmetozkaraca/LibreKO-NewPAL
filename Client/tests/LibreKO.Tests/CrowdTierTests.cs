using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LibreKO.Crowd;
using Xunit;

namespace LibreKO.Tests;

public class CrowdAnimatorTests
{
    private static readonly ClipSpec Idle = new(0, 2.0, true);
    private static readonly ClipSpec Swing = new(1, 1.0, false);
    private static readonly ClipSpec Run = new(2, 0.8, true);

    [Fact]
    public void ALoopingClipWrapsItsPosition()
    {
        var motion = new CrowdAnimator();
        motion.Play(Idle, 0, now: 10.0);

        Assert.Equal(0.5, motion.Position(12.5), 6);
        Assert.Equal(Idle.Key, motion.Current(100.0));
    }

    [Fact]
    public void AOneShotHoldsItsLastFrameAndStopsBeingCurrent()
    {
        var motion = new CrowdAnimator();
        motion.Play(Swing, 0, now: 0.0);

        Assert.Equal(Swing.Key, motion.Current(0.5));
        Assert.Equal(CrowdAnimator.NoClip, motion.Current(1.5));
        Assert.Equal(Swing.Length, motion.Position(1.5), 6);
        Assert.Equal(Swing, motion.Assigned);
    }

    [Fact]
    public void AQueuedClipStartsExactlyWhenTheOneShotEnds()
    {
        var motion = new CrowdAnimator { DefaultBlend = 0.2 };
        motion.Play(Swing, 0, now: 0.0);
        motion.Queue(Idle);

        var sample = motion.Sample(1.1);

        Assert.Equal(Idle, sample.A);
        Assert.Equal(0.1, sample.TimeA, 6);
        Assert.Equal(Swing, sample.B);
        Assert.Equal(0.5f, sample.WeightB, 3);
    }

    [Fact]
    public void ACrossfadeHandsOverLinearly()
    {
        var motion = new CrowdAnimator();
        motion.Play(Idle, 0, now: 0.0);
        motion.Play(Run, 0.2, now: 1.0);

        Assert.Equal(1f, motion.Sample(1.0).WeightB, 3);
        Assert.Equal(0.25f, motion.Sample(1.15).WeightB, 3);
        Assert.False(motion.Sample(1.3).Blending);
    }

    [Fact]
    public void ReplayingTheRunningClipDoesNotRestartIt()
    {
        var motion = new CrowdAnimator();
        motion.Play(Idle, 0, now: 0.0);
        motion.Play(Idle, 0.2, now: 0.7);

        Assert.Equal(0.9, motion.Position(0.9), 6);
        Assert.False(motion.Sample(0.8).Blending);
    }

    [Fact]
    public void ReplayingAFinishedOneShotRestartsIt()
    {
        var motion = new CrowdAnimator();
        motion.Play(Swing, 0, now: 0.0);
        motion.Play(Swing, 0, now: 3.0);

        Assert.Equal(0.25, motion.Position(3.25), 6);
    }

    [Fact]
    public void PlayingSomethingNewDropsTheQueue()
    {
        var motion = new CrowdAnimator();
        motion.Play(Swing, 0, now: 0.0);
        motion.Queue(Idle);
        motion.Play(Run, 0, now: 0.2);

        Assert.Empty(motion.Queued);
        Assert.Equal(Run.Key, motion.Current(5.0));
    }

    [Fact]
    public void RestoreResumesWhereTheNodeRigLeftOff()
    {
        var motion = new CrowdAnimator();

        motion.Restore(Swing, 0.4, new[] { Idle }, Idle.Key, now: 10.0);

        Assert.Equal(0.6, motion.Position(10.2), 6);
        Assert.Equal(Idle.Key, motion.LastLoop);
        Assert.Equal(Idle, motion.Sample(11.0).A);
    }

    [Fact]
    public void SkippingSettlesADeathClipAtItsEnd()
    {
        var motion = new CrowdAnimator();
        motion.Play(Idle, 0, now: 0.0);
        motion.Play(Swing, 0.2, now: 1.0);

        motion.Skip(Swing.Length);

        var sample = motion.Sample(1.0);
        Assert.Equal(Swing.Length, sample.TimeA, 6);
        Assert.False(sample.Blending);
    }

    [Fact]
    public void EveryStartedClipCountsAsANewPlayForEventTiming()
    {
        var motion = new CrowdAnimator();
        motion.Play(Swing, 0, now: 0.0);
        motion.Queue(Idle);
        motion.Play(Swing, 0, now: 0.5);

        Assert.Equal(1, motion.Plays);
        motion.Play(Swing, 0, now: 2.0);
        Assert.Equal(2, motion.Plays);
        motion.Queue(Idle);
        motion.Sample(3.5);
        Assert.Equal(3, motion.Plays);
    }

    [Fact]
    public void LoopMarksAreKeptForTheReturnClip()
    {
        var motion = new CrowdAnimator();

        motion.MarkLoop(Run.Key);

        Assert.Equal(Run.Key, motion.LastLoop);
    }
}

public class CrowdTieringTests
{
    private static bool[] Choose(int quota, params TierCandidate[] candidates)
    {
        var detailed = new bool[candidates.Length];
        CrowdTiering.Choose(candidates, quota, detailed, new List<int>());
        return detailed;
    }

    private static TierCandidate At(float distance, bool forced = false, bool detailed = false) =>
        new(distance * distance, forced, detailed, CrowdCapable: true);

    [Fact]
    public void TheNearestCharactersGetTheDetailedRig()
    {
        var detailed = Choose(2, At(30), At(5), At(50), At(10));

        Assert.Equal(new[] { false, true, false, true }, detailed);
    }

    [Fact]
    public void ForcedCharactersAreDetailedOutsideTheQuota()
    {
        var detailed = Choose(1, At(200, forced: true), At(5), At(6));

        Assert.Equal(new[] { true, true, false }, detailed);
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
        var detailed = Choose(1, new TierCandidate(40f * 40f, false, Detailed: true, CrowdCapable: true, Recent: true), At(5f));

        Assert.Equal(new[] { true, false }, detailed);
    }

    [Fact]
    public void AFreshlyDemotedCharacterWaitsBeforeComingBack()
    {
        var detailed = Choose(1, new TierCandidate(2f * 2f, false, Detailed: false, CrowdCapable: true, Recent: true), At(30f));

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

    [Fact]
    public void CharactersWithoutACrowdModelStayDetailed()
    {
        var detailed = Choose(0, new TierCandidate(100f, false, false, CrowdCapable: false), At(1));

        Assert.Equal(new[] { true, false }, detailed);
    }
}

public class CrowdMembersTests
{
    [Fact]
    public void MembersPackSlotAndParameterPairs()
    {
        var members = new CrowdMembers();
        members.Set(4, 40);
        members.Set(9, 90);

        Assert.Equal(new uint[] { 4, 40, 9, 90 }, members.Packed.ToArray());
        Assert.True(members.Dirty);
    }

    [Fact]
    public void AnUnchangedParameterDoesNotDirtyTheBucket()
    {
        var members = new CrowdMembers();
        members.Set(4, 40);
        members.Dirty = false;

        members.Set(4, 40);
        Assert.False(members.Dirty);
        members.Set(4, 41);
        Assert.True(members.Dirty);
    }

    [Fact]
    public void RemovingMovesTheLastMemberIntoTheGap()
    {
        var members = new CrowdMembers();
        members.Set(1, 10);
        members.Set(2, 20);
        members.Set(3, 30);

        Assert.True(members.Remove(1));
        Assert.False(members.Remove(1));

        Assert.Equal(new uint[] { 3, 30, 2, 20 }, members.Packed.ToArray());
        members.Remove(3);
        Assert.Equal(new uint[] { 2, 20 }, members.Packed.ToArray());
    }

    [Fact]
    public void TheBucketGrowsPastItsInitialCapacity()
    {
        var members = new CrowdMembers();
        for (int i = 0; i < CrowdMembers.MinCapacity * 3; i++) members.Set(i, (uint)i);

        Assert.Equal(CrowdMembers.MinCapacity * 3, members.Count);
        Assert.True(members.Capacity >= members.Count);
        Assert.Equal((uint)(CrowdMembers.MinCapacity * 3 - 1), members.Packed[^1]);
    }

    [Fact]
    public void SlotsAreReusedAfterRelease()
    {
        var pool = new SlotPool();
        int a = pool.Take();
        int b = pool.Take();
        pool.Release(a);

        Assert.Equal(a, pool.Take());
        Assert.Equal(2, pool.HighWater);
        Assert.NotEqual(a, b);
        Assert.Throws<ArgumentOutOfRangeException>(() => pool.Release(5));
    }
}

public class CrowdPackingTests
{
    [Fact]
    public void AnEntityPacksIntoItsOwnSlot()
    {
        var data = new float[CrowdPacking.FloatsPerEntity * 2];
        var pose = new CrowdPose
        {
            Position = new Vector3(1, 2, 3), YawRadians = 0.5f, Scale = 1.5f, CullRadius = 2f, CullCenterY = 0.9f,
            Alpha = 0.4f, A = new FramePick(10, 11, 0.25f), FrameB = 40, WeightB = 0.3f,
        };

        CrowdPacking.WriteEntity(data, 1, pose);

        Assert.All(data.Take(CrowdPacking.FloatsPerEntity), v => Assert.Equal(0f, v));
        Assert.Equal(new[] { 1f, 2f, 3f, 0.5f, 1.5f, 2f, 0.9f, 0.4f, 10.25f, 11f, 40f, 0.3f },
                     data.Skip(CrowdPacking.FloatsPerEntity).ToArray());
        CrowdPacking.Hide(data, 1);
        Assert.Equal(0f, data[CrowdPacking.FloatsPerEntity + CrowdPacking.AlphaIndex]);
    }

    [Fact]
    public void TheMemberParameterCarriesTintShineAndGlow()
    {
        uint param = CrowdPacking.Param(new Color(1f, 0.5f, 0f), shineLevel: 3, glowKind: 2);

        Assert.Equal(255u, param & CrowdPacking.ChannelMask);
        Assert.Equal(128u, (param >> CrowdPacking.ChannelBits) & CrowdPacking.ChannelMask);
        Assert.Equal(0u, (param >> (2 * CrowdPacking.ChannelBits)) & CrowdPacking.ChannelMask);
        Assert.Equal(3u, (param >> CrowdPacking.ShineShift) & CrowdPacking.ShineMask);
        Assert.Equal(2u, (param >> CrowdPacking.GlowShift) & CrowdPacking.GlowMask);
    }

    [Fact]
    public void ShineLevelsAreClampedToTheShaderTable()
    {
        uint param = CrowdPacking.Param(Colors.White, shineLevel: 9, glowKind: 0);

        Assert.Equal((uint)(CrowdPacking.ShineLevels - 1), (param >> CrowdPacking.ShineShift) & CrowdPacking.ShineMask);
    }

    [Fact]
    public void TheEntityTransformMatchesTheCullShaderRows()
    {
        const float yaw = 0.7f, scale = 1.3f;
        var position = new Vector3(4, 5, 6);

        var t = CrowdPacking.EntityTransform(position, yaw, scale);

        float c = MathF.Cos(yaw) * scale, s = MathF.Sin(yaw) * scale;
        var rows = new float[BonePose.FloatsPerMatrix];
        BonePose.Write(t, rows);
        var expected = new[] { c, 0f, s, 4f, 0f, scale, 0f, 5f, -s, 0f, c, 6f };
        for (int i = 0; i < rows.Length; i++) Assert.Equal(expected[i], rows[i], 4);
    }

    [Fact]
    public void TheCullShaderIsGeneratedWithoutPlaceholders()
    {
        string source = CrowdCull.Source();

        Assert.DoesNotContain("{{", source);
        Assert.Contains($"local_size_x = {CrowdCull.GroupSize}", source);
        Assert.Contains($">> {CrowdPacking.GlowShift}u", source);
    }
}

public class WeaponBoneTests
{
    [Fact]
    public void TheRightHandWeaponRidesTheFirstBoneUnderTheRightWrist()
    {
        string[] names = { "Hips", "Right Wrist", "LeftWrist", "End_Site", "End_Site_2" };
        int[] parents = { -1, 0, 0, 2, 1 };

        Assert.Equal(4, WeaponBones.For(names, parents, right: true, itemId: 0));
    }

    [Fact]
    public void AWristWithoutChildrenHoldsTheWeaponItself()
    {
        string[] names = { "Hips", "RightWrist" };
        int[] parents = { -1, 0 };

        Assert.Equal(1, WeaponBones.For(names, parents, right: true, itemId: 0));
    }
}
