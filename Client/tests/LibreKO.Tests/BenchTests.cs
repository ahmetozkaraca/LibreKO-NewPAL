using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class BenchTests
{
    private const double Tolerance = 1e-9;

    [Fact]
    public void AnEvenFrameRateSummarisesToThatRate()
    {
        var stats = new FrameStats();
        for (int i = 0; i < 600; i++) stats.Add(1000.0 / 60.0);

        var summary = stats.Summarize();

        Assert.Equal(600, summary.Frames);
        Assert.Equal(10.0, summary.Seconds, 6);
        Assert.Equal(60.0, summary.AverageFps, 6);
        Assert.Equal(60.0, summary.OnePercentLowFps, 6);
        Assert.Equal(0, summary.FramesOverBudget);
    }

    [Fact]
    public void TheOnePercentLowAveragesTheSlowestHundredth()
    {
        var stats = new FrameStats();
        for (int i = 0; i < 198; i++) stats.Add(10.0);
        stats.Add(50.0);
        stats.Add(100.0);

        var summary = stats.Summarize();

        Assert.Equal(1000.0 * 2 / 150.0, summary.OnePercentLowFps, 6);
        Assert.Equal(100.0, summary.WorstMs, 6);
        Assert.Equal(2, summary.FramesOverBudget);
        Assert.Equal(10.0, summary.MedianMs, 6);
        Assert.Equal(10.0, summary.P99Ms, 6);
    }

    [Fact]
    public void NoFramesSummariseToZero()
    {
        Assert.Equal(default, new FrameStats().Summarize());
    }

    [Fact]
    public void ASeriesTracksItsAverageAndPeak()
    {
        var series = new Series();
        series.Add(2);
        series.Add(-4);
        series.Add(8);

        Assert.Equal(3, series.Count);
        Assert.Equal(2.0, series.Average, 6);
        Assert.Equal(8.0, series.Max, 6);
        Assert.Equal(0.0, new Series().Average, 6);
    }

    [Fact]
    public void BenchArgumentsBuildAnAutomaticPlan()
    {
        var plan = BenchPlan.FromArgs(new[]
        {
            "--host=127.0.0.1", "--bench-login=bench:secret:x", "--bench-char=Runner",
            "--bench-crowd=250", "--bench-warmup=5", "--bench-seconds=30", "--bench-quit",
        });

        Assert.NotNull(plan);
        Assert.Equal("bench", plan!.Account);
        Assert.Equal("secret:x", plan.Password);
        Assert.Equal("Runner", plan.Character);
        Assert.Equal(250, plan.Crowd);
        Assert.Equal(5.0, plan.WarmupSeconds, 6);
        Assert.Equal(30.0, plan.RecordSeconds, 6);
        Assert.True(plan.QuitWhenDone);
        Assert.True(plan.AutoLogin);
    }

    [Fact]
    public void WithoutBenchArgumentsThereIsNoPlan()
    {
        Assert.Null(BenchPlan.FromArgs(new[] { "--host=127.0.0.1", "--dev=1" }));
    }

    [Fact]
    public void BadOrExtremeBenchValuesAreClamped()
    {
        var plan = BenchPlan.FromArgs(new[] { "--bench-crowd=99999", "--bench-seconds=0", "--bench-warmup=abc" })!;

        Assert.Equal(BenchPlan.MaxCrowd, plan.Crowd);
        Assert.Equal(1.0, plan.RecordSeconds, 6);
        Assert.Equal(BenchPlan.DefaultWarmupSeconds, plan.WarmupSeconds, 6);
        Assert.False(plan.AutoLogin);
    }

    [Fact]
    public void AManualPlanNeverLogsInOrQuits()
    {
        var plan = BenchPlan.Manual(45, 120);

        Assert.False(plan.AutoLogin);
        Assert.False(plan.QuitWhenDone);
        Assert.Equal(45.0, plan.RecordSeconds, Tolerance);
        Assert.Equal(120, plan.Crowd);
    }

    [Fact]
    public void CrowdSetupStepsAreSplitAndTrimmed()
    {
        var plan = BenchPlan.FromArgs(new[] { "--bench-crowd-setup=skills mixed; rate 1 ;;sync on" })!;

        Assert.Equal(new[] { "skills mixed", "rate 1", "sync on" }, plan.CrowdSetup);
    }
}
