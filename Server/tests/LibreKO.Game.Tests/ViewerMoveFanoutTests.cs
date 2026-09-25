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
    public async Task AMoveDiscardedWhileTheTickIsPublishingIsNeverSent()
    {
        var world = CappedWorld();
        var mover = world.Join(1, MoverX, Z);
        var viewer = world.Join(2, NearX, Z);
        InterestWorld.Show(viewer, mover);
        InterestWorld.Move(mover, MoverX + 5);

        Task tick;
        using (mover.Interest.Fanout.Enter())
        {
            tick = Task.Run(world.Tick);
            Thread.Sleep(TimeSpan.FromMilliseconds(200));
            tick.IsCompleted.Should().BeFalse("publishing waits for a warp that holds the mover's fanout lock");
            world.Fanout.Discard(mover);
        }

        await tick;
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
    public void AnOutboxKeepsOnlyTheNewestMoveOfEachMover()
    {
        var outbox = new MoveOutbox();
        outbox.Add(new MoveBatchPacketWriter.PlayerMove(1, 10, 0, 0, 45, InterestWorld.Moving));
        outbox.Add(new MoveBatchPacketWriter.PlayerMove(2, 20, 0, 0, 45, InterestWorld.Moving));
        outbox.Add(new MoveBatchPacketWriter.PlayerMove(1, 11, 0, 0, 45, InterestWorld.Moving));
        outbox.Add(new MoveBatchPacketWriter.NpcMove(10_001, 1, 0, 0, 20));
        outbox.Add(new MoveBatchPacketWriter.NpcMove(10_001, 2, 0, 0, 20));
        outbox.Discard(2);

        List<MoveBatchPacketWriter.PlayerMove> players = [];
        List<MoveBatchPacketWriter.NpcMove> npcs = [];
        outbox.Flush(0, (_, p, n) =>
        {
            players.AddRange(p);
            npcs.AddRange(n);
        });

        players.Select(move => (move.CharacterId, move.X)).Should().Equal((1, (ushort)11));
        npcs.Select(move => move.X).Should().Equal((short)2);
    }
}
