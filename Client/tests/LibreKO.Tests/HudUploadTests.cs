using LibreKO.Network;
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
    private const long Launched = 10;
    private const long Drawn = Launched + AtlasBatches<string>.DrawsToSettle;

    [Fact]
    public void NothingPendingNeedsNoRender()
    {
        var batches = new AtlasBatches<string>();

        Assert.False(batches.Launch(Launched));
    }

    [Fact]
    public void QueuedEntriesRenderInOneBatchAndSettleAfterTheDraw()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Queue("b");

        Assert.True(batches.Launch(Launched));

        var settled = new List<string>();
        batches.Settle(Drawn, settled.Add);
        Assert.Equal(new[] { "a", "b" }, settled);
    }

    [Fact]
    public void ABatchDoesNotSettleWhileNoFrameWasDrawn()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Launch(Launched);

        var settled = new List<string>();
        batches.Settle(Launched, settled.Add);
        batches.Settle(Drawn - 1, settled.Add);
        Assert.Empty(settled);

        batches.Settle(Drawn, settled.Add);
        Assert.Equal(new[] { "a" }, settled);
    }

    [Fact]
    public void EntriesQueuedDuringARenderWaitForTheNextBatch()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Launch(Launched);
        batches.Queue("b");

        Assert.False(batches.Launch(Launched));
        var settled = new List<string>();
        batches.Settle(Drawn, settled.Add);
        Assert.Equal(new[] { "a" }, settled);

        Assert.True(batches.Launch(Drawn));
        batches.Settle(Drawn + AtlasBatches<string>.DrawsToSettle, settled.Add);
        Assert.Equal(new[] { "a", "b" }, settled);
    }

    [Fact]
    public void ClearingDropsEveryBatch()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Launch(Launched);
        batches.Queue("b");

        batches.Clear();

        var settled = new List<string>();
        batches.Settle(Drawn, settled.Add);
        Assert.Empty(settled);
        Assert.False(batches.Launch(Drawn));
    }

    [Fact]
    public void AForgottenEntryNeverSettles()
    {
        var batches = new AtlasBatches<string>();
        batches.Queue("a");
        batches.Queue("b");
        batches.Launch(Launched);

        batches.Forget("a");

        var settled = new List<string>();
        batches.Settle(Drawn, settled.Add);
        Assert.Equal(new[] { "b" }, settled);
    }
}

public class BubbleBudgetTests
{
    private const float Near = 10f * 10f;
    private const float Far = 30f * 30f;
    private const float OutOfRange = (BubbleBudget.MaxDistance + 1f) * (BubbleBudget.MaxDistance + 1f);

    [Fact]
    public void ChatBeyondTheBubbleRangeGetsNoBubble() =>
        Assert.Equal(BubbleVerdict.Reject, BubbleBudget.Judge(OutOfRange, false, 0, 0f));

    [Fact]
    public void BubblesAreAddedWhileUnderTheCap() =>
        Assert.Equal(BubbleVerdict.Add, BubbleBudget.Judge(Near, false, BubbleBudget.MaxBubbles - 1, Far));

    [Fact]
    public void AtTheCapACloserSpeakerReplacesTheFarthestBubble() =>
        Assert.Equal(BubbleVerdict.ReplaceFarthest, BubbleBudget.Judge(Near, false, BubbleBudget.MaxBubbles, Far));

    [Fact]
    public void AtTheCapAFartherSpeakerGetsNoBubble() =>
        Assert.Equal(BubbleVerdict.Reject, BubbleBudget.Judge(Far, false, BubbleBudget.MaxBubbles, Near));

    [Fact]
    public void OwnAndPartyChatIgnoreTheBubbleRange()
    {
        Assert.True(BubbleBudget.Exempt(true, ChatChannel.General));
        Assert.True(BubbleBudget.Exempt(false, ChatChannel.Party));
        Assert.False(BubbleBudget.Exempt(false, ChatChannel.General));
        Assert.Equal(BubbleVerdict.Add, BubbleBudget.Judge(OutOfRange, true, 0, 0f));
    }

    [Fact]
    public void AnExemptSpeakerOutranksEveryDistantBubbleAtTheCap()
    {
        Assert.Equal(BubbleVerdict.ReplaceFarthest, BubbleBudget.Judge(OutOfRange, true, BubbleBudget.MaxBubbles, Near));
        Assert.Equal(0f, BubbleBudget.Rank(true, OutOfRange));
        Assert.Equal(Far, BubbleBudget.Rank(false, Far));
    }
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
