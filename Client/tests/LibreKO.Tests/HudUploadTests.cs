using Xunit;

namespace LibreKO.Tests;

public class UploadGateTests
{
    [Fact]
    public void TheFirstUploadAlwaysGoesThrough() =>
        Assert.True(new UploadGate().Changed(new float[] { 1f, 2f }));

    [Fact]
    public void AnUnchangedBufferIsNotUploadedAgain()
    {
        var gate = new UploadGate();
        var data = new float[] { 1f, 2f, 3f };
        gate.Changed(data);

        Assert.False(gate.Changed(data));
    }

    [Fact]
    public void AnyChangedValueOrLengthUploads()
    {
        var gate = new UploadGate();
        gate.Changed(new float[] { 1f, 2f, 3f });

        Assert.True(gate.Changed(new float[] { 1f, 2f, 4f }));
        Assert.True(gate.Changed(new float[] { 1f, 2f }));
        Assert.True(gate.Changed(System.Array.Empty<float>()));
    }

    [Fact]
    public void InvalidatingForcesTheNextUpload()
    {
        var gate = new UploadGate();
        var data = new float[] { 5f };
        gate.Changed(data);

        gate.Invalidate();

        Assert.True(gate.Changed(data));
    }
}

public class AtlasBatchesTests
{
    [Fact]
    public void NothingPendingNeedsNoRender()
    {
        var batches = new AtlasBatches<string>();

        Assert.False(batches.Launch());
    }

    [Fact]
    public void QueuedEntriesRenderInOneBatchAndSettleAfterwards()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Queue("b");

        Assert.True(batches.Launch());
        Assert.Equal(0, batches.Pending);
        Assert.Equal(2, batches.InFlight);

        var settled = new List<string>();
        batches.Settle(settled.Add);
        Assert.Equal(new[] { "a", "b" }, settled);
        Assert.Equal(0, batches.InFlight);
    }

    [Fact]
    public void EntriesQueuedDuringARenderWaitForTheNextBatch()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Launch();
        batches.Queue("b");

        var settled = new List<string>();
        batches.Settle(settled.Add);

        Assert.Equal(new[] { "a" }, settled);
        Assert.Equal(1, batches.Pending);
    }

    [Fact]
    public void ClearingDropsEveryBatch()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Launch();
        batches.Queue("b");

        batches.Clear();

        Assert.Equal(0, batches.Pending);
        Assert.Equal(0, batches.InFlight);
    }

    [Fact]
    public void AForgottenEntryNeverSettles()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Queue("b");
        batches.Launch();

        batches.Forget("a");

        var settled = new List<string>();
        batches.Settle(settled.Add);
        Assert.Equal(new[] { "b" }, settled);
    }
}

public class BubbleBudgetTests
{
    private const float Near = 10f * 10f;
    private const float Far = 30f * 30f;

    [Fact]
    public void ChatBeyondTheBubbleRangeGetsNoBubble() =>
        Assert.Equal(BubbleVerdict.Reject,
            BubbleBudget.Judge((BubbleBudget.MaxDistance + 1f) * (BubbleBudget.MaxDistance + 1f), 0, 0f));

    [Fact]
    public void BubblesAreAddedWhileUnderTheCap() =>
        Assert.Equal(BubbleVerdict.Add, BubbleBudget.Judge(Near, BubbleBudget.MaxBubbles - 1, Far));

    [Fact]
    public void AtTheCapACloserSpeakerReplacesTheFarthestBubble() =>
        Assert.Equal(BubbleVerdict.ReplaceFarthest, BubbleBudget.Judge(Near, BubbleBudget.MaxBubbles, Far));

    [Fact]
    public void AtTheCapAFartherSpeakerGetsNoBubble() =>
        Assert.Equal(BubbleVerdict.Reject, BubbleBudget.Judge(Far, BubbleBudget.MaxBubbles, Near));
}

public class LoadingCacheTests
{
    [Fact]
    public void AnUnknownKeyIsMissingUntilItsLoadBegins()
    {
        var cache = new LoadingCache<string>();

        Assert.Equal(LoadState.Missing, cache.State("a", out _));
        Assert.True(cache.Begin("a"));
        Assert.Equal(LoadState.Loading, cache.State("a", out _));
        Assert.False(cache.Begin("a"));
    }

    [Fact]
    public void AFinishedLoadIsReadyWithItsValue()
    {
        var cache = new LoadingCache<string>();
        cache.Begin("a");

        cache.Finish("a", "value");

        Assert.Equal(LoadState.Ready, cache.State("a", out var value));
        Assert.Equal("value", value);
        Assert.Empty(cache.Loading);
    }

    [Fact]
    public void AFailedLoadIsRememberedAndNotRetried()
    {
        var cache = new LoadingCache<string>();
        cache.Begin("a");

        cache.Finish("a", null);

        Assert.Equal(LoadState.Failed, cache.State("a", out _));
        Assert.False(cache.Begin("a"));
    }
}
