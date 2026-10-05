using Xunit;

namespace LibreKO.Tests;

public class ResolutionGovernorTests
{
    private const double Budget = 10.0;
    private const double FrameStep = 1.0 / 60.0;

    private static double Feed(ResolutionGovernor governor, double gpuMs, double from, double seconds,
                               out bool changed)
    {
        changed = false;
        double t = from;
        for (; t < from + seconds; t += FrameStep)
            changed |= governor.Sample(gpuMs, Budget, t);
        return t;
    }

    private static double FeedUntilChange(ResolutionGovernor governor, double gpuMs, double from)
    {
        double t = from;
        while (!governor.Sample(gpuMs, Budget, t)) t += FrameStep;
        return t;
    }

    [Fact]
    public void StaysAtFullScaleWhileTheGpuKeepsUp()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1f, 0);

        Feed(governor, Budget * 0.9, 0, 10, out bool changed);

        Assert.False(changed);
        Assert.Equal(1f, governor.Scale);
    }

    [Fact]
    public void DropsTheScaleWhenTheGpuIsOverBudget()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1f, 0);

        Feed(governor, Budget * 1.5, 0, ResolutionGovernor.CooldownSeconds + ResolutionGovernor.WindowSeconds + 0.1,
             out bool changed);

        Assert.True(changed);
        Assert.True(governor.Scale < 1f);
        Assert.True(governor.Scale >= ResolutionGovernor.MinScale);
    }

    [Fact]
    public void NeverChangesTwiceWithinTheCooldown()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1f, 0);
        double changedAt = FeedUntilChange(governor, Budget * 3, 0);
        float afterFirst = governor.Scale;

        Feed(governor, Budget * 3, changedAt + FrameStep, ResolutionGovernor.CooldownSeconds - 2 * FrameStep,
             out bool changed);

        Assert.False(changed);
        Assert.Equal(afterFirst, governor.Scale);
    }

    [Fact]
    public void NeverGoesBelowTheMinimum()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1f, 0);

        Feed(governor, Budget * 50, 0, 60, out _);

        Assert.Equal(ResolutionGovernor.MinScale, governor.Scale, 3);
    }

    [Fact]
    public void RecoversSlowlyOnceTheLoadDrops()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1f, 0);
        double t = Feed(governor, Budget * 1.5, 0, 4, out _);
        float lowered = governor.Scale;

        Feed(governor, Budget * 0.3, t, 60, out _);

        Assert.True(lowered < 1f);
        Assert.Equal(1f, governor.Scale, 3);
    }

    [Fact]
    public void HoldsInsideTheHysteresisBand()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1f, 0);
        double t = FeedUntilChange(governor, Budget * 1.5, 0);
        t = Feed(governor, Budget * 0.85, t + FrameStep, ResolutionGovernor.WindowSeconds * 2, out _);
        float lowered = governor.Scale;

        Feed(governor, Budget * 0.85, t, 60, out bool changed);

        Assert.False(changed);
        Assert.Equal(lowered, governor.Scale);
    }

    [Fact]
    public void IgnoresMissingMeasurements()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1f, 0);

        Feed(governor, 0, 0, 10, out bool changed);

        Assert.False(changed);
    }

    [Fact]
    public void NeverRisesAboveTheConfiguredScale()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(0.77f, 0);

        Feed(governor, Budget * 0.1, 0, 60, out _);

        Assert.Equal(0.77f, governor.Scale, 3);
    }

    [Fact]
    public void ReadsTheGpuTimeAtMostOncePerSampleInterval()
    {
        const int fastFrames = 240;
        var governor = new ResolutionGovernor();
        int reads = 0;

        for (int frame = 0; frame < fastFrames; frame++)
            if (governor.SampleDue(frame / (double)fastFrames)) reads++;

        int perSecond = (int)Math.Round(1.0 / ResolutionGovernor.SampleSeconds);
        Assert.InRange(reads, perSecond - 1, perSecond);
    }

    [Fact]
    public void StillAdaptsWhenSampledAtTheReadInterval()
    {
        var governor = new ResolutionGovernor();
        governor.Reset(1f, 0);
        double t = ResolutionGovernor.CooldownSeconds;

        while (!governor.Sample(Budget * 2, Budget, t)) t += ResolutionGovernor.SampleSeconds;

        Assert.True(governor.Scale < 1f);
    }

    [Theory]
    [InlineData(0, 144.0, true, 1000.0 / 144.0)]
    [InlineData(60, 144.0, true, 1000.0 / 60.0)]
    [InlineData(120, 0.0, false, 1000.0 / 120.0)]
    [InlineData(0, 0.0, false, 1000.0 / ResolutionGovernor.FallbackTargetFps)]
    public void BudgetFollowsTheFrameRateTarget(int cap, double refresh, bool vsync, double frameMs)
    {
        Assert.Equal(frameMs * ResolutionGovernor.GpuShareOfFrame, ResolutionGovernor.BudgetMs(cap, refresh, vsync), 6);
    }
}
