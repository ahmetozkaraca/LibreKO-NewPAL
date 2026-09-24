using System.Collections.Generic;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class ClipPlanTests
{
    private static readonly HashSet<string> Clips = new()
    {
        "basic", "walk", "run", "breath_sword0", "attack_sword0_A", "dead0", "sit", "fishing2",
    };

    private static readonly Dictionary<int, string> ByIndex = new()
    {
        [0] = "basic",
        [1] = "walk",
        [2] = "run",
        [32] = "breath_sword0",
        [33] = "attack_sword0_A",
        [152] = "fishing2",
    };

    [Fact]
    public void LocomotionAndStanceClipsLoop()
    {
        var plan = ClipPlan.For(Clips, ByIndex, new ClipUse
        {
            LoopSlots = new[] { 0, 1, 2, 3, 32 },
            LoopNames = new[] { "sit", "idle" },
        });

        Assert.Equal(new HashSet<string> { "basic", "walk", "run", "breath_sword0", "sit" }, plan.Looping);
    }

    [Fact]
    public void ActionsAndDeathsDoNotLoop()
    {
        var plan = ClipPlan.For(Clips, ByIndex, new ClipUse { LoopSlots = new[] { 0, 1, 2 } });

        Assert.DoesNotContain("attack_sword0_A", plan.Looping);
        Assert.DoesNotContain("dead0", plan.Looping);
    }

    [Fact]
    public void EveryLoopGetsAOneShotCopyWhenActionsCanReachIt()
    {
        var plan = ClipPlan.For(Clips, ByIndex, new ClipUse
        {
            LoopSlots = new[] { 0, 32 },
            LoopNames = new[] { "sit" },
            LoopsAlsoPlayOnce = true,
        });

        Assert.Equal(plan.Looping, plan.OnceTwins);
    }

    [Fact]
    public void OnlyNamedOneShotSlotsGetACopyOtherwise()
    {
        var plan = ClipPlan.For(Clips, ByIndex, new ClipUse
        {
            LoopSlots = new[] { 0, 1, 2 },
            OnceSlots = new[] { 1, 33 },
        });

        Assert.Equal(new HashSet<string> { "walk" }, plan.OnceTwins);
    }

    [Fact]
    public void HeldActionsGetALoopingCopyUnlessTheyAlreadyLoop()
    {
        var plan = ClipPlan.For(Clips, ByIndex, new ClipUse
        {
            LoopSlots = new[] { 0 },
            HoldSlots = new[] { 152, 0 },
            HoldNames = new[] { "attack_sword0_A", "missing" },
        });

        Assert.Equal(new HashSet<string> { "fishing2", "attack_sword0_A" }, plan.LoopTwins);
    }

    [Fact]
    public void ClipsTheModelDoesNotHaveAreIgnored()
    {
        var plan = ClipPlan.For(Clips, ByIndex, new ClipUse
        {
            LoopSlots = new[] { 3, 99 },
            LoopNames = new[] { "walk_reverse" },
            LoopsAlsoPlayOnce = true,
        });

        Assert.Empty(plan.Looping);
        Assert.Empty(plan.OnceTwins);
    }

    [Fact]
    public void AnActionFromALoopReturnsToThatLoop()
    {
        Assert.Equal("run", ClipPlan.ReturnTo("run", currentLoops: true, lastLoop: "basic"));
    }

    [Fact]
    public void AnActionThatInterruptsAnotherReturnsToTheLastLoop()
    {
        Assert.Equal("basic", ClipPlan.ReturnTo("attack_sword0_A@once", currentLoops: false, lastLoop: "basic"));
    }

    [Fact]
    public void NothingIsQueuedWithoutAnyLoopToReturnTo()
    {
        Assert.Null(ClipPlan.ReturnTo("", currentLoops: false, lastLoop: ""));
        Assert.Null(ClipPlan.ReturnTo("dead0", currentLoops: false, lastLoop: ""));
    }
}
