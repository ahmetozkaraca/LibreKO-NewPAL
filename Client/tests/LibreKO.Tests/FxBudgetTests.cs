using Xunit;

namespace LibreKO.Tests;

public class FxBudgetTests
{
    private const float Near = 10f;
    private const float SmoothFrame = 1f / 60f;
    private const float SlowFrame = 1f / 20f;
    private const float CappedFrame = 1f / 30f;
    private const float FiftyHzFrame = 1f / 50f;
    private const float HighRefreshFrame = 1f / 144f;

    private static FxGrade OtherNearby(FxBudget budget, Config.OthersFxLevel level = Config.OthersFxLevel.Full) =>
        budget.Decide(FxRelation.Other, Near, onScreen: true, level);

    [Fact]
    public void OwnEffectsAreAlwaysFullEvenWhenOthersAreOff()
    {
        var budget = new FxBudget();
        budget.AddLive(FxBudget.LivePartCap * 2);

        Assert.Equal(FxGrade.Full, budget.Decide(FxRelation.Own, 500f, onScreen: false, Config.OthersFxLevel.Off));
    }

    [Fact]
    public void OffHidesAlliesAndStrangers()
    {
        var budget = new FxBudget();

        Assert.Equal(FxGrade.Skip, budget.Decide(FxRelation.Ally, Near, true, Config.OthersFxLevel.Off));
        Assert.Equal(FxGrade.Skip, OtherNearby(budget, Config.OthersFxLevel.Off));
    }

    [Fact]
    public void ReducedGivesOthersTheLiteVariant()
    {
        var budget = new FxBudget();

        Assert.Equal(FxGrade.Lite, budget.Decide(FxRelation.Ally, Near, true, Config.OthersFxLevel.Reduced));
        Assert.Equal(FxGrade.Lite, OtherNearby(budget, Config.OthersFxLevel.Reduced));
        Assert.Equal(FxGrade.Full, OtherNearby(budget));
    }

    [Fact]
    public void StrangersOffScreenOrFarAwayAreSkipped()
    {
        var budget = new FxBudget();

        Assert.Equal(FxGrade.Skip, budget.Decide(FxRelation.Other, Near, onScreen: false, Config.OthersFxLevel.Full));
        Assert.Equal(FxGrade.Skip,
            budget.Decide(FxRelation.Other, FxBudget.OthersRange + 1f, onScreen: true, Config.OthersFxLevel.Full));
        Assert.Equal(FxGrade.Full,
            budget.Decide(FxRelation.Ally, FxBudget.OthersRange + 1f, onScreen: false, Config.OthersFxLevel.Full));
    }

    [Fact]
    public void StrangersAreCappedPerFrame()
    {
        var budget = new FxBudget();
        for (int i = 0; i < FxBudget.OthersPerFrame; i++)
            Assert.Equal(FxGrade.Full, OtherNearby(budget));

        Assert.Equal(FxGrade.Skip, OtherNearby(budget));
        Assert.Equal(FxGrade.Full, budget.Decide(FxRelation.Ally, Near, true, Config.OthersFxLevel.Full));

        budget.BeginFrame(SmoothFrame, SmoothFrame);
        Assert.Equal(FxGrade.Full, OtherNearby(budget));
    }

    [Fact]
    public void ReducedHasALowerPerFrameCap()
    {
        var budget = new FxBudget();
        for (int i = 0; i < FxBudget.ReducedOthersPerFrame; i++)
            Assert.Equal(FxGrade.Lite, OtherNearby(budget, Config.OthersFxLevel.Reduced));

        Assert.Equal(FxGrade.Skip, OtherNearby(budget, Config.OthersFxLevel.Reduced));
    }

    [Fact]
    public void StrangersAreDroppedBeforeAlliesWhenManyPartsAreLive()
    {
        var budget = new FxBudget();
        budget.AddLive((int)(FxBudget.LivePartCap * FxBudget.OthersShareOfCap));

        Assert.Equal(FxGrade.Skip, OtherNearby(budget));
        Assert.Equal(FxGrade.Full, budget.Decide(FxRelation.Ally, Near, true, Config.OthersFxLevel.Full));

        budget.AddLive(FxBudget.LivePartCap);
        Assert.Equal(FxGrade.Skip, budget.Decide(FxRelation.Ally, Near, true, Config.OthersFxLevel.Full));

        budget.RemoveLive(FxBudget.LivePartCap * 2);
        Assert.Equal(0, budget.LiveParts);
        Assert.Equal(FxGrade.Full, OtherNearby(budget));
    }

    [Fact]
    public void SlowFramesStepOthersDownAndFastFramesBringThemBack()
    {
        var budget = new FxBudget();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 1.5f);

        Assert.Equal(Config.OthersFxLevel.Reduced, budget.Effective(Config.OthersFxLevel.Full));
        Assert.Equal(FxGrade.Lite, OtherNearby(budget));

        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 1.5f);
        Assert.Equal(Config.OthersFxLevel.Off, budget.Effective(Config.OthersFxLevel.Full));
        Assert.Equal(FxGrade.Full, budget.Decide(FxRelation.Own, Near, true, Config.OthersFxLevel.Full));

        RunFor(budget, SmoothFrame, FxAutoDegrade.StepUpSeconds * 1.5f);
        Assert.Equal(Config.OthersFxLevel.Reduced, budget.Effective(Config.OthersFxLevel.Full));

        RunFor(budget, SmoothFrame, FxAutoDegrade.StepUpSeconds * 1.5f);
        Assert.Equal(Config.OthersFxLevel.Full, budget.Effective(Config.OthersFxLevel.Full));
    }

    [Fact]
    public void ASingleHitchDoesNotDegrade()
    {
        var degrade = new FxAutoDegrade();
        for (int i = 0; i < 60; i++) degrade.Observe(SmoothFrame, SmoothFrame);
        degrade.Observe(2f, SmoothFrame);
        for (int i = 0; i < 60; i++) degrade.Observe(SmoothFrame, SmoothFrame);

        Assert.Equal(Config.OthersFxLevel.Full, degrade.Level);
    }

    [Theory]
    [InlineData(CappedFrame)]
    [InlineData(FiftyHzFrame)]
    public void FramesAtALowTargetRateAreNotMistakenForSlowFrames(float target)
    {
        var budget = new FxBudget();
        RunFor(budget, target, FxAutoDegrade.StepUpSeconds * 3f, target);

        Assert.Equal(Config.OthersFxLevel.Full, budget.Effective(Config.OthersFxLevel.Full));
    }

    [Fact]
    public void FramesWellBelowALowTargetStillDegradeAndRecoverAtTheTarget()
    {
        var budget = new FxBudget();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 2.5f, CappedFrame);

        Assert.Equal(Config.OthersFxLevel.Reduced, budget.Effective(Config.OthersFxLevel.Full));

        RunFor(budget, CappedFrame, FxAutoDegrade.StepUpSeconds * 1.5f, CappedFrame);
        Assert.Equal(Config.OthersFxLevel.Full, budget.Effective(Config.OthersFxLevel.Full));
    }

    [Fact]
    public void TheSameFramesDegradeWhenTheTargetIsHigher()
    {
        var budget = new FxBudget();
        RunFor(budget, CappedFrame, FxAutoDegrade.StepDownSeconds * 2f);

        Assert.Equal(Config.OthersFxLevel.Reduced, budget.Effective(Config.OthersFxLevel.Full));
    }

    [Fact]
    public void AHighTargetDoesNotTightenTheBudget()
    {
        var budget = new FxBudget();
        RunFor(budget, SmoothFrame, FxAutoDegrade.StepUpSeconds * 3f, HighRefreshFrame);

        Assert.Equal(Config.OthersFxLevel.Full, budget.Effective(Config.OthersFxLevel.Full));
    }

    [Fact]
    public void TheSettingIsNeverRaisedByAutoDegrade()
    {
        var budget = new FxBudget();

        Assert.Equal(Config.OthersFxLevel.Reduced, budget.Effective(Config.OthersFxLevel.Reduced));
    }

    [Fact]
    public void SuspendedFramesNeverDegrade()
    {
        var budget = new FxBudget();
        budget.Suspend();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 3f);

        Assert.Equal(Config.OthersFxLevel.Full, budget.Effective(Config.OthersFxLevel.Full));

        budget.Resume();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 1.5f);
        Assert.Equal(Config.OthersFxLevel.Reduced, budget.Effective(Config.OthersFxLevel.Full));
    }

    [Fact]
    public void SuspendClearsADegradeAndResumeWhileSamplingKeepsIt()
    {
        var budget = new FxBudget();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 1.5f);
        budget.Resume();

        Assert.Equal(Config.OthersFxLevel.Reduced, budget.Effective(Config.OthersFxLevel.Full));

        budget.Suspend();
        Assert.Equal(Config.OthersFxLevel.Full, budget.Effective(Config.OthersFxLevel.Full));
    }

    [Fact]
    public void SuspendStillCapsStrangersPerFrame()
    {
        var budget = new FxBudget();
        budget.Suspend();
        for (int i = 0; i < FxBudget.OthersPerFrame; i++) OtherNearby(budget);

        Assert.Equal(FxGrade.Skip, OtherNearby(budget));

        budget.BeginFrame(SlowFrame, SmoothFrame);
        Assert.Equal(FxGrade.Full, OtherNearby(budget));
    }

    private static void RunFor(FxBudget budget, float frame, float seconds, float target = SmoothFrame)
    {
        for (float t = 0f; t < seconds; t += frame) budget.BeginFrame(frame, target);
    }
}
