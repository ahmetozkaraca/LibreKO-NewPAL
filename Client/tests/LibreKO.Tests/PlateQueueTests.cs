using Xunit;

namespace LibreKO.Tests;

public class PlateQueueTests
{
    private sealed class Slot : IQueuedPlate
    {
        public int QueuedSerial { get; set; } = -1;
    }

    [Fact]
    public void ADrivenPlateIsDrawnOncePerFrame()
    {
        var queue = new PlateQueue<Slot>();
        var plate = new Slot();

        Assert.True(queue.Offer(plate, 1f));
        Assert.False(queue.Offer(plate, 1f));
        Assert.Equal(1, queue.Count);
        Assert.Same(plate, queue[0]);
    }

    [Fact]
    public void AnInvisiblePlateIsNotQueued()
    {
        var queue = new PlateQueue<Slot>();

        Assert.False(queue.Offer(new Slot(), 0f));
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void APlateMustBeDrivenAgainEveryFrame()
    {
        var queue = new PlateQueue<Slot>();
        var plate = new Slot();
        queue.Offer(plate, 1f);

        queue.EndFrame();

        Assert.Equal(0, queue.Count);
        Assert.True(queue.Offer(plate, 1f));
    }
}
