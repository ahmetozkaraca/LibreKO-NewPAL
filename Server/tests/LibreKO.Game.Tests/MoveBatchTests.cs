using FluentAssertions;
using LibreKO.Common.Gameplay;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class MoveBatchTests
{
    private const float Z = 100f;
    private const float X = 100f;

    private static InterestWorld BatchingWorld() => new(interest => interest.BatchMovement = true);

    [Fact]
    public void EachBatchEntryIsTheBodyOfTheRetailSinglePacket()
    {
        MoveBatchPacketWriter.PlayerMove[] players =
        [
            new(1, 1000, 2000, 30, 45, 3),
            new(2, 1010, 2010, 31, -45, 0),
        ];
        MoveBatchPacketWriter.NpcMove[] npcs = [new(10001, -5, 1234, 12, 20)];

        var batch = MoveBatchPacketWriter.Batch(players, npcs);

        var expected = new List<byte>();
        expected.AddRange(BitConverter.GetBytes((short)players.Length));
        foreach (var move in players)
            expected.AddRange(MovementPacketWriter.Move(move.CharacterId, move.X, move.Z, move.Y, move.Speed, move.Echo).GetData());
        expected.AddRange(BitConverter.GetBytes((short)npcs.Length));
        foreach (var move in npcs)
            expected.AddRange(NpcSpawnPacketWriter.Move(move.UniqueId, move.X, move.Z, move.Y, move.Rate).GetData());

        batch.GetOpcode().Should().Be((byte)GameOpcodes.GS_MOVE_BATCH);
        batch.GetData().Should().Equal(expected);
    }

    [Fact]
    public void ABatchNeverCarriesMoreThanItsLimitPerKind()
    {
        var tooMany = new MoveBatchPacketWriter.PlayerMove[MoveBatchPacketWriter.MaxMovesPerKind + 1];

        var write = () => MoveBatchPacketWriter.Batch(tooMany, []);

        write.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(ClientCapabilities.MoveBatch, true)]
    [InlineData(ClientCapabilities.None, false)]
    public async Task AClientOnlyGetsBatchesOnceItAdvertisesThem(ClientCapabilities capabilities, bool accepts)
    {
        var world = BatchingWorld();
        var viewer = world.Join(1, X, Z);
        var coordinator = new ClientSettingsPacketCoordinator(
            world.Sessions, world.Policy, Substitute.For<ILogger<ClientSettingsPacketCoordinator>>());
        var packet = new Packet(GameOpcodes.GS_CLIENT_SETTINGS);
        packet.WriteByte(ClientSettingsPacketCoordinator.SubCapabilities);
        packet.WriteUInt((uint)capabilities);
        packet.ResetOffset();

        await coordinator.HandleAsync(viewer.Client, packet);

        viewer.Interest.AcceptsMoveBatch.Should().Be(accepts);
    }

    [Fact]
    public void AnAdvertisingViewerGetsOneBatchPerTickAndOthersKeepSinglePackets()
    {
        var world = BatchingWorld();
        var batched = world.Join(1, X, Z);
        var retail = world.Join(2, X + 1, Z);
        batched.Interest.AcceptsMoveBatch = true;
        var movers = Enumerable.Range(10, 3).Select(id => world.Join(id, X + id, Z)).ToList();

        foreach (var mover in movers)
            InterestWorld.Move(mover, mover.X + 1);
        world.Tick();

        world.Received(batched).Where(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE_BATCH).Should().ContainSingle();
        world.Received(batched).Should().NotContain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE);
        movers.Should().OnlyContain(mover => world.PlayerMovesOf(batched, mover).Count == 1);
        world.Received(retail).Where(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE).Should().HaveCount(movers.Count);
        world.Received(retail).Should().NotContain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE_BATCH);
    }

    [Fact]
    public void ALoneMoveStaysARetailPacketSharedWithEveryViewer()
    {
        var world = BatchingWorld();
        var batched = world.Join(1, X, Z);
        var retail = world.Join(2, X + 1, Z);
        batched.Interest.AcceptsMoveBatch = true;
        var mover = world.Join(3, X + 2, Z);

        InterestWorld.Move(mover, X + 3);
        world.Tick();

        var single = world.Received(batched).Should().ContainSingle().Subject;
        single.GetOpcode().Should().Be((byte)GameOpcodes.GS_MOVE);
        world.Received(retail).Should().ContainSingle().Which.Should().BeSameAs(single);
    }

    [Fact]
    public async Task NpcMovesAreHeldUntilTheOutboxFlushes()
    {
        var world = BatchingWorld();
        var viewer = world.Join(1, X, Z);
        viewer.Interest.AcceptsMoveBatch = true;
        var first = world.Spawn(X + 2, Z);
        var second = world.Spawn(X + 3, Z);

        await world.Fanout.PublishNpcMoveAsync(first, moveRate: 20);
        await world.Fanout.PublishNpcMoveAsync(second, moveRate: 20);
        world.Received(viewer).Should().BeEmpty();

        world.Fanout.FlushOutboxes();

        world.Received(viewer).Should().ContainSingle().Which.GetOpcode().Should().Be((byte)GameOpcodes.GS_MOVE_BATCH);
        world.NpcMovesOf(viewer, first).Should().ContainSingle();
        world.NpcMovesOf(viewer, second).Should().ContainSingle();
    }

    [Fact]
    public async Task AMoveOfAnNpcThatDiedBeforeTheFlushIsDropped()
    {
        var world = BatchingWorld();
        var viewer = world.Join(1, X, Z);
        viewer.Interest.AcceptsMoveBatch = true;
        var npc = world.Spawn(X + 2, Z);

        await world.Fanout.PublishNpcMoveAsync(npc, moveRate: 20);
        npc.ApplyDamage(InterestWorld.FullHp);
        world.Fanout.FlushOutboxes();

        world.Received(viewer).Should().BeEmpty("a late move would stand the corpse back up on the client");
    }

    [Fact]
    public void AWarpDiscardsTheMoversMovesStillQueuedInViewerOutboxes()
    {
        var world = BatchingWorld();
        var viewer = world.Join(1, X, Z);
        viewer.Interest.AcceptsMoveBatch = true;
        var warper = world.Join(2, X + 1, Z);
        var walker = world.Join(3, X + 2, Z);
        viewer.Interest.Outbox.Add(new MoveBatchPacketWriter.PlayerMove(warper.CharacterId, 1010, 1000, 0, 45, InterestWorld.Moving));
        viewer.Interest.Outbox.Add(new MoveBatchPacketWriter.PlayerMove(walker.CharacterId, 1020, 1000, 0, 45, InterestWorld.Moving));
        InterestWorld.Move(warper, X + 3);

        world.Fanout.Discard(warper);
        world.Tick();

        world.PlayerMovesOf(viewer, warper).Should().BeEmpty("a move from before the warp would pull the player back");
        world.PlayerMovesOf(viewer, walker).Should().ContainSingle();
    }

    [Fact]
    public void ACrowdLargerThanOneBatchIsSplit()
    {
        var world = BatchingWorld();
        var viewer = world.Join(1, X, Z);
        viewer.Interest.AcceptsMoveBatch = true;
        var movers = Enumerable.Range(10, MoveBatchPacketWriter.MaxMovesPerKind + 1)
            .Select(id => world.Join(id, X + 1, Z))
            .ToList();

        foreach (var mover in movers)
        {
            mover.Interest.AcceptsMoveBatch = true;
            InterestWorld.Move(mover, X + 2);
        }
        world.Tick();

        world.Received(viewer).Should().HaveCount(2).And.OnlyContain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE_BATCH);
        movers.Should().OnlyContain(mover => world.PlayerMovesOf(viewer, mover).Count == 1);
    }
}
