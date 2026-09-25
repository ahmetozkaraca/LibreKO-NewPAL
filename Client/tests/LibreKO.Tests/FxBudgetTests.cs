using Xunit;

namespace LibreKO.Tests;

public class FxBudgetTests
{
    private const float Near = 10f;
    private const float SmoothFrame = 1f / 60f;
    private const float SlowFrame = 1f / 20f;
    private const float CappedFrame = 1f / 30f;
    private const float HighRefreshFrame = 1f / 144f;

    private static FxGrade EnemyNearby(FxBudget budget, FxQuality quality = FxQuality.Full) =>
        budget.Decide(FxAudience.Enemy, Near, onScreen: true, quality);

    [Theory]
    [InlineData(FxQuality.Full, FxGrade.Full)]
    [InlineData(FxQuality.Reduced, FxGrade.Lite)]
    [InlineData(FxQuality.Minimal, FxGrade.Core)]
    [InlineData(FxQuality.Off, FxGrade.Skip)]
    public void EachQualityMapsToItsGrade(FxQuality quality, FxGrade grade)
    {
        Assert.Equal(grade, FxGrades.Of(quality));
        Assert.Equal(grade, new FxBudget().Decide(FxAudience.Self, 500f, onScreen: false, quality));
    }

    [Fact]
    public void LighterGradesThinTheirParticles()
    {
        Assert.Equal(1f, FxGrades.Density(FxGrade.Full));
        Assert.True(FxGrades.Density(FxGrade.Lite) < 1f);
        Assert.True(FxGrades.Density(FxGrade.Core) < FxGrades.Density(FxGrade.Lite));
        Assert.Equal(0f, FxGrades.Density(FxGrade.Skip));
    }

    [Fact]
    public void OwnEffectsIgnoreDistanceScreenAndCaps()
    {
        var budget = new FxBudget();
        budget.AddLive(FxBudget.LivePartCap * 2);

        Assert.Equal(FxGrade.Full, budget.Decide(FxAudience.Self, 500f, onScreen: false, FxQuality.Full));
    }

    [Fact]
    public void OffHidesThatAudienceOnly()
    {
        var budget = new FxBudget();

        Assert.Equal(FxGrade.Skip, EnemyNearby(budget, FxQuality.Off));
        Assert.Equal(FxGrade.Full, budget.Decide(FxAudience.Ally, Near, true, FxQuality.Full));
    }

    [Fact]
    public void OthersOffScreenOrFarAwayAreSkippedButThePartyIsNot()
    {
        var budget = new FxBudget();

        Assert.Equal(FxGrade.Skip, budget.Decide(FxAudience.Ally, Near, onScreen: false, FxQuality.Full));
        Assert.Equal(FxGrade.Skip, budget.Decide(FxAudience.Enemy, FxBudget.OthersRange + 1f, true, FxQuality.Full));
        Assert.Equal(FxGrade.Full, budget.Decide(FxAudience.Party, FxBudget.OthersRange + 1f, false, FxQuality.Full));
    }

    [Fact]
    public void OthersAreCappedPerFrame()
    {
        var budget = new FxBudget();
        for (int i = 0; i < budget.PerFrameCap; i++)
            Assert.Equal(FxGrade.Full, EnemyNearby(budget));

        Assert.Equal(FxGrade.Skip, EnemyNearby(budget));
        Assert.Equal(FxGrade.Full, budget.Decide(FxAudience.Party, Near, true, FxQuality.Full));

        budget.BeginFrame(SmoothFrame, SmoothFrame);
        Assert.Equal(FxGrade.Full, EnemyNearby(budget));
    }

    [Fact]
    public void OthersAreDroppedBeforeThePartyWhenManyPartsAreLive()
    {
        var budget = new FxBudget();
        budget.AddLive((int)(FxBudget.LivePartCap * FxBudget.OthersShareOfCap));

        Assert.Equal(FxGrade.Skip, EnemyNearby(budget));
        Assert.Equal(FxGrade.Full, budget.Decide(FxAudience.Party, Near, true, FxQuality.Full));

        budget.AddLive(FxBudget.LivePartCap);
        Assert.Equal(FxGrade.Skip, budget.Decide(FxAudience.Party, Near, true, FxQuality.Full));

        budget.RemoveLive(FxBudget.LivePartCap * 2);
        Assert.Equal(0, budget.LiveParts);
        Assert.Equal(FxGrade.Full, EnemyNearby(budget));
    }

    [Fact]
    public void SlowFramesDegradeOneStepAtATimeAndNeverTurnOthersOff()
    {
        var budget = new FxBudget();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 1.5f);

        Assert.Equal(1, budget.DegradeLevel);
        Assert.Equal(FxGrade.Full, EnemyNearby(budget));
        Assert.True(budget.Density(FxAudience.Enemy) < 1f);

        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * (FxAutoDegrade.MaxLevel + 2));
        Assert.Equal(FxAutoDegrade.MaxLevel, budget.DegradeLevel);
        budget.BeginFrame(SlowFrame, SmoothFrame);
        Assert.Equal(FxGrade.Core, EnemyNearby(budget));
        Assert.Equal(FxGrade.Core, budget.Decide(FxAudience.Ally, Near, true, FxQuality.Full));
        Assert.Equal(FxGrade.Full, budget.Decide(FxAudience.Party, Near, true, FxQuality.Full));
        Assert.Equal(FxGrade.Full, budget.Decide(FxAudience.Self, Near, true, FxQuality.Full));
        Assert.Equal(1f, budget.Density(FxAudience.Party));
    }

    [Fact]
    public void EnemiesDegradeBeforeAllies()
    {
        var degrade = new FxAutoDegrade();
        for (int level = 0; level <= FxAutoDegrade.MaxLevel; level++)
        {
            Assert.True(degrade.Floor(FxAudience.Enemy) >= degrade.Floor(FxAudience.Ally));
            Assert.Equal(FxQuality.Full, degrade.Floor(FxAudience.Party));
            Assert.NotEqual(FxQuality.Off, degrade.Floor(FxAudience.Enemy));
            RunFor(degrade, SlowFrame, FxAutoDegrade.StepDownSeconds * 1.1f, SmoothFrame);
        }
    }

    [Fact]
    public void FastFramesRecoverOneStepAtATime()
    {
        var budget = new FxBudget();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 2.5f);
        Assert.Equal(2, budget.DegradeLevel);

        RunFor(budget, SmoothFrame, FxAutoDegrade.StepUpSeconds * 1.5f);
        Assert.Equal(1, budget.DegradeLevel);

        RunFor(budget, SmoothFrame, FxAutoDegrade.StepUpSeconds * 1.5f);
        Assert.Equal(0, budget.DegradeLevel);
    }

    [Fact]
    public void ASingleHitchDoesNotDegrade()
    {
        var degrade = new FxAutoDegrade();
        for (int i = 0; i < 60; i++) degrade.Observe(SmoothFrame, SmoothFrame);
        degrade.Observe(2f, SmoothFrame);
        for (int i = 0; i < 60; i++) degrade.Observe(SmoothFrame, SmoothFrame);

        Assert.Equal(0, degrade.Level);
    }

    [Fact]
    public void FramesAtTheTargetRateAreNotMistakenForSlowFrames()
    {
        var budget = new FxBudget();
        RunFor(budget, CappedFrame, FxAutoDegrade.StepUpSeconds * 3f, CappedFrame);

        Assert.Equal(0, budget.DegradeLevel);
    }

    [Fact]
    public void AHighTargetIsHonouredWithHysteresis()
    {
        var degrade = new FxAutoDegrade();
        float slightlySlow = HighRefreshFrame * (FxAutoDegrade.TargetBudgetRatio + FxAutoDegrade.TargetRecoverRatio) / 2f;
        RunFor(degrade, slightlySlow, FxAutoDegrade.StepDownSeconds * 4f, HighRefreshFrame);
        Assert.Equal(0, degrade.Level);

        RunFor(degrade, SmoothFrame, FxAutoDegrade.StepDownSeconds * 1.5f, HighRefreshFrame);
        Assert.Equal(1, degrade.Level);

        RunFor(degrade, slightlySlow, FxAutoDegrade.StepUpSeconds * 3f, HighRefreshFrame);
        Assert.Equal(1, degrade.Level);
    }

    [Fact]
    public void TheSettingIsNeverRaisedByAutoDegrade()
    {
        var budget = new FxBudget();

        Assert.Equal(FxQuality.Reduced, budget.Effective(FxAudience.Enemy, FxQuality.Reduced));
        Assert.Equal(FxQuality.Off, budget.Effective(FxAudience.Enemy, FxQuality.Off));
    }

    [Fact]
    public void SuspendedFramesNeverDegradeAndSuspendClearsADegrade()
    {
        var budget = new FxBudget();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 1.5f);
        Assert.Equal(1, budget.DegradeLevel);

        budget.Suspend();
        Assert.Equal(0, budget.DegradeLevel);
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 3f);
        Assert.Equal(0, budget.DegradeLevel);

        budget.Resume();
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * 1.5f);
        Assert.Equal(1, budget.DegradeLevel);
    }

    [Fact]
    public void DegradingLowersThePerFrameCap()
    {
        var budget = new FxBudget();
        int full = budget.PerFrameCap;
        RunFor(budget, SlowFrame, FxAutoDegrade.StepDownSeconds * (FxAutoDegrade.MaxLevel + 2));

        Assert.True(budget.PerFrameCap < full);
        Assert.True(budget.PerFrameCap >= 1);
    }

    private static void RunFor(FxBudget budget, float frame, float seconds, float target = SmoothFrame)
    {
        for (float t = 0f; t < seconds; t += frame) budget.BeginFrame(frame, target);
    }

    private static void RunFor(FxAutoDegrade degrade, float frame, float seconds, float target)
    {
        for (float t = 0f; t < seconds; t += frame) degrade.Observe(frame, target);
    }
}
