using FluentAssertions;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;

namespace LibreKO.Game.Tests;

public class ViewerMoveFanoutTests
{
    private const float Z = 100f;
    private const float MoverX = 97f;
    private const float NearX = 107f;
    private const float FarX = 191f;
    private const int TicksPerSecond = 10;
    private const int QueueLimit = 100;
    private const int Congested = 500;
    private const int EarlyFarTick = 16;

    private static InterestWorld CappedWorld(bool batches = false) => new(interest =>
    {
        interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap;
        interest.TieredMovement = true;
        interest.NearDistance = 40f;
        interest.MidDistance = 90f;
        interest.MidRateHz = 2f;
        interest.FarRateHz = 0.5f;
        interest.BatchMovement = batches;
        interest.DroppableQueueLimit = QueueLimit;
    });

    [Fact]
    public void AFarViewerGetsOnlyTheLatestPositionAtItsSlowerRate()
    {
        var world = CappedWorld();
        var mover = world.Join(1, MoverX, Z);
        var near = world.Join(2, NearX, Z);
        var far = world.Join(3, FarX, Z);
        InterestWorld.Show(near, mover);
        InterestWorld.Show(far, mover);

        for (var tick = 0; tick < EarlyFarTick; tick++)
        {
            InterestWorld.Move(mover, MoverX - tick);
            world.Tick();
        }

        world.PlayerMovesOf(far, mover).Should().HaveCount(1, "a far viewer is updated every two seconds");

        InterestWorld.Move(mover, MoverX - EarlyFarTick);
        world.Tick();

        world.PlayerMovesOf(near, mover).Should().HaveCount(EarlyFarTick + 1);
        world.PlayerMovesOf(far, mover).Should().HaveCount(2);
        world.PlayerMovesOf(far, mover).Last().X.Should().Be((ushort)((MoverX - EarlyFarTick) * 10));
    }

    [Fact]
    public void ANearRateHalvesNearUpdatesButNotAPartyMembers()
    {
        var world = new InterestWorld(interest =>
        {
            interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap;
            interest.TieredMovement = true;
            interest.NearDistance = 40f;
            interest.NearRateHz = TicksPerSecond / 2f;
        });
        var mover = world.Join(1, MoverX, Z);
        var near = world.Join(2, NearX, Z);
        var partner = world.Join(3, NearX, Z + 1);
        mover.PartyIndex = 1;
        partner.PartyIndex = 1;
        InterestWorld.Show(near, mover);
        InterestWorld.Show(partner, mover);

        for (var tick = 0; tick < 2 * TicksPerSecond; tick++)
        {
            InterestWorld.Move(mover, MoverX - tick);
            world.Tick();
        }

        world.PlayerMovesOf(partner, mover).Should().HaveCount(2 * TicksPerSecond);
        world.PlayerMovesOf(near, mover).Should().HaveCountGreaterThanOrEqualTo(TicksPerSecond - 1)
            .And.HaveCountLessThanOrEqualTo(TicksPerSecond + 1);
    }

    [Fact]
    public void AStopReachesAFarViewerOnTheNextTick()
    {
        var world = CappedWorld();
        var mover = world.Join(1, MoverX, Z);
        var far = world.Join(2, FarX, Z);
        InterestWorld.Show(far, mover);

        InterestWorld.Move(mover, MoverX);
        world.Tick();
        InterestWorld.Move(mover, MoverX + 1, WorldMovementService.MoveEchoFinish);
        world.Tick();

        world.PlayerMovesOf(far, mover).Last().Echo.Should().Be(WorldMovementService.MoveEchoFinish);
    }

    [Fact]
    public void ACongestedViewerIsSkippedAndThenCatchesUpWithTheLatestPositionOnly()
    {
        var world = CappedWorld();
        var mover = world.Join(1, MoverX, Z);
        var viewer = world.Join(2, NearX, Z);
        InterestWorld.Show(viewer, mover);
        InterestWorld.Congest(viewer, Congested);

        for (var step = 1; step <= 3; step++)
        {
            InterestWorld.Move(mover, MoverX + step);
            world.Tick();
        }

        world.PlayerMovesOf(viewer, mover).Should().BeEmpty();

        InterestWorld.Congest(viewer, 0);
        world.Tick();

        world.PlayerMovesOf(viewer, mover).Should().Equal(((ushort)((MoverX + 3) * 10), InterestWorld.Moving));
    }

    [Fact]
    public void AWarpedMoverDoesNotSendItsHeldBackMoveToAFarViewer()
    {
        var world = CappedWorld();
        var mover = world.Join(1, MoverX, Z);
        var far = world.Join(2, FarX, Z);
        InterestWorld.Show(far, mover);

        InterestWorld.Move(mover, MoverX);
        world.Tick();
        InterestWorld.Move(mover, MoverX + 2);
        world.Tick();
        world.Fanout.Discard(mover);

        for (var tick = 0; tick < 3 * TicksPerSecond; tick++)
            world.Tick();

        world.PlayerMovesOf(far, mover).Should().ContainSingle();
    }

    [Fact]
    public async Task ADiscardWaitsForAViewerPassInFlightSoTheWarpNeverOvertakesAnOldMove()
    {
        var world = CappedWorld();
        var mover = world.Join(1, MoverX, Z);
        var viewer = world.Join(2, NearX, Z);
        InterestWorld.Show(viewer, mover);
        using var passHeld = new ManualResetEventSlim();
        using var releasePass = new ManualResetEventSlim();

        var pass = Task.Run(() => viewer.Interest.Visible.Visit(
            0,
            static (in int _, UserSession _, ref MoveDelivery _) => { },
            _ =>
            {
                passHeld.Set();
                releasePass.Wait();
            }));
        passHeld.Wait();
        var discard = Task.Run(() => world.Fanout.Discard(mover));
        Thread.Sleep(TimeSpan.FromMilliseconds(200));

        discard.IsCompleted.Should().BeFalse("a warp waits until every viewer pass that may hold the old move has sent it");
        releasePass.Set();
        await pass;
        await discard;
        mover.Interest.Published!.Settled.Should().BeTrue();
    }

    [Fact]
    public void AMoveDiscardedBeforeTheTickIsNeverSent()
    {
        var world = CappedWorld();
        var mover = world.Join(1, MoverX, Z);
        var viewer = world.Join(2, NearX, Z);
        InterestWorld.Show(viewer, mover);
        InterestWorld.Move(mover, MoverX + 5);

        world.Fanout.Discard(mover);
        world.Tick();

        world.PlayerMovesOf(viewer, mover).Should().BeEmpty();
    }

    [Fact]
    public void ABatchingViewerGetsItsVisibleMoversInOneBatch()
    {
        var world = CappedWorld(batches: true);
        var viewer = world.Join(1, MoverX, Z);
        viewer.Interest.AcceptsMoveBatch = true;
        var movers = Enumerable.Range(10, 4).Select(id => world.Join(id, MoverX + id, Z)).ToArray();
        InterestWorld.Show(viewer, movers[..3]);

        foreach (var mover in movers)
            InterestWorld.Move(mover, mover.X + 1);
        world.Tick();

        movers[..3].Should().OnlyContain(mover => world.PlayerMovesOf(viewer, mover).Count == 1);
        world.PlayerMovesOf(viewer, movers[3]).Should().BeEmpty();
    }

    [Fact]
    public void AnNpcOutboxKeepsOnlyTheNewestMoveOfEachNpcAndEmptiesOnDrain()
    {
        var outbox = new NpcMoveOutbox();
        outbox.Add(new MoveBatchPacketWriter.NpcMove(10_001, 1, 0, 0, 20));
        outbox.Add(new MoveBatchPacketWriter.NpcMove(10_002, 5, 0, 0, 20));
        outbox.Add(new MoveBatchPacketWriter.NpcMove(10_001, 2, 0, 0, 20));

        List<MoveBatchPacketWriter.NpcMove> npcs = [];
        outbox.DrainTo(npcs);
        List<MoveBatchPacketWriter.NpcMove> again = [];
        outbox.DrainTo(again);

        npcs.Select(move => (move.UniqueId, move.X)).Should().Equal((10_001, (short)2), (10_002, (short)5));
        again.Should().BeEmpty();
    }
}
