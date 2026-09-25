using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LibreKO.Crowd;
using LibreKO.Domain;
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
