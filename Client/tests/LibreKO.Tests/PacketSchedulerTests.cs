using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class PacketSchedulerTests
{
    private const long Budget = 10;
    private const long MaxDeferral = 100;
    private const long HandleCost = 4;

    private sealed class Clock
    {
        public long Now;
        public long Read() => Now;
    }

    private static FrameBudget Frame(Clock clock) => new(clock.Read, Budget, MaxDeferral);

    private static List<string> Drain(PacketScheduler<string> scheduler, Clock clock)
    {
        var handled = new List<string>();
        scheduler.Drain(item => { handled.Add(item); clock.Now += HandleCost; }, Frame(clock));
        return handled;
    }

    [Fact]
    public void WorldPacketsAreHandledInArrivalOrder()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        scheduler.Enqueue("a", PacketLane.World, clock.Now);
        scheduler.Enqueue("b", PacketLane.World, clock.Now);

        Assert.Equal(["a", "b"], Drain(scheduler, clock));
    }

    [Fact]
    public void PriorityPacketsOvertakeWorldPackets()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        scheduler.Enqueue("spawn", PacketLane.World, clock.Now);
        scheduler.Enqueue("hp", PacketLane.Priority, clock.Now);
        scheduler.Enqueue("move", PacketLane.World, clock.Now);
        scheduler.Enqueue("reply", PacketLane.Priority, clock.Now);

        Assert.Equal(["hp", "reply", "spawn", "move"], [.. Drain(scheduler, clock), .. Drain(scheduler, clock)]);
    }

    [Fact]
    public void ABarrierRunsAfterEverythingBeforeItAndBeforeEverythingAfterIt()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        scheduler.Enqueue("hp-before", PacketLane.Priority, clock.Now);
        for (int i = 0; i < 5; i++) scheduler.Enqueue($"old-{i}", PacketLane.World, clock.Now);
        scheduler.Enqueue("zone", PacketLane.Barrier, clock.Now);
        scheduler.Enqueue("new", PacketLane.World, clock.Now);
        scheduler.Enqueue("hp-after", PacketLane.Priority, clock.Now);

        var handled = Drain(scheduler, clock);

        Assert.Equal(["hp-before", "old-0", "old-1", "old-2", "old-3", "old-4", "zone", "hp-after"], handled[..8]);
    }

    [Fact]
    public void TheWorldLaneStopsWhenTheBudgetIsSpent()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        for (int i = 0; i < 10; i++) scheduler.Enqueue($"w{i}", PacketLane.World, clock.Now);

        Assert.Equal(["w0", "w1", "w2"], Drain(scheduler, clock));
        Assert.Equal(["w3", "w4", "w5"], Drain(scheduler, clock));
    }

    [Fact]
    public void AtLeastOneWorldPacketRunsEveryFrame()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        scheduler.Enqueue("slow-priority", PacketLane.Priority, clock.Now);
        scheduler.Enqueue("w0", PacketLane.World, clock.Now);
        scheduler.Enqueue("w1", PacketLane.World, clock.Now);

        var handled = new List<string>();
        scheduler.Drain(item => { handled.Add(item); clock.Now += Budget * 2; }, Frame(clock));

        Assert.Equal(["slow-priority", "w0"], handled);
    }

    [Fact]
    public void PriorityPacketsAreNeverHeldBackByTheBudget()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        for (int i = 0; i < 20; i++) scheduler.Enqueue($"p{i}", PacketLane.Priority, clock.Now);

        Assert.Equal(20, Drain(scheduler, clock).Count);
    }

    [Fact]
    public void AnOverdueBacklogGetsALargerButBoundedFrame()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        for (int i = 0; i < 10; i++) scheduler.Enqueue($"w{i}", PacketLane.World, clock.Now);
        int fresh = Drain(scheduler, clock).Count;

        for (int i = 0; i < 20; i++) scheduler.Enqueue($"o{i}", PacketLane.World, clock.Now);
        clock.Now += MaxDeferral;
        long frameStart = clock.Now;
        int overdue = Drain(scheduler, clock).Count;

        Assert.True(overdue > fresh);
        Assert.True(clock.Now - frameStart <= FrameBudget.MaxCatchUp * Budget + HandleCost);
    }

    [Fact]
    public void ABacklogIsSpreadAcrossFramesAndNoFrameRunsLong()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        for (int i = 0; i < 200; i++) scheduler.Enqueue($"w{i}", PacketLane.World, clock.Now);

        var order = new List<string>();
        int frames = 0;
        while (order.Count < 200)
        {
            long frameStart = clock.Now;
            order.AddRange(Drain(scheduler, clock));
            Assert.True(clock.Now - frameStart <= FrameBudget.MaxCatchUp * Budget + HandleCost);
            clock.Now += Budget;
            frames++;
        }

        Assert.True(frames > 1);
        Assert.Equal(Enumerable.Range(0, 200).Select(i => $"w{i}"), order);
    }

    [Fact]
    public void AWorldPacketThatIsNotReadyHoldsBackEverythingBehindIt()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        scheduler.Enqueue("a", PacketLane.World, clock.Now);
        scheduler.Enqueue("wait", PacketLane.World, clock.Now);
        scheduler.Enqueue("b", PacketLane.World, clock.Now);
        bool open = false;
        var handled = new List<string>();

        scheduler.Drain(handled.Add, Frame(clock), (item, _) => open || item != "wait");
        Assert.Equal(["a"], handled);

        open = true;
        scheduler.Drain(handled.Add, Frame(clock), (item, _) => open || item != "wait");
        Assert.Equal(["a", "wait", "b"], handled);
    }

    [Fact]
    public void ClearDiscardsEveryPendingPacket()
    {
        var clock = new Clock();
        var scheduler = new PacketScheduler<string>();
        scheduler.Enqueue("w", PacketLane.World, clock.Now);
        scheduler.Enqueue("p", PacketLane.Priority, clock.Now);
        scheduler.Enqueue("b", PacketLane.Barrier, clock.Now);

        var discarded = new List<string>();
        scheduler.Clear(discarded.Add);

        Assert.Equal(["p", "w", "b"], discarded);
        Assert.Empty(Drain(scheduler, clock));
    }
}
