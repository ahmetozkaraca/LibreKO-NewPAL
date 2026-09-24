using FluentAssertions;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class NpcRegionShiftTests
{
    private const float Span = RegionManager.RegionSize;
    private const float Middle = RegionManager.RegionSize / 2;

    [Fact]
    public void OnlyViewersWhoLoseOrGainTheNpcHearAboutIt()
    {
        var world = new InterestWorld();
        var oldOnly = world.Join(1, At(1), At(2));
        var bothAtOrigin = world.Join(2, At(2), At(2));
        var newOnly = world.Join(3, At(4), At(2));
        var bothDiagonal = world.Join(4, At(3), At(3));
        var oldOnlyCorner = world.Join(5, At(1), At(1));
        var newOnlyCorner = world.Join(6, At(4), At(3));
        var npc = world.Spawn(At(2), At(2));
        var outPacket = NpcPacketMapper.BuildInOutPacket(npc, InOutType.Out);
        var inPacket = NpcPacketMapper.BuildInOutPacket(npc, InOutType.In);

        npc.X = At(3);
        var origin = world.Sessions.Regions.UpdateNpcRegion(npc);
        world.Sessions.Regions.BroadcastNpcRegionShift(npc, origin!.Value.X, origin.Value.Z, outPacket, inPacket);

        origin.Should().Be((2, 2));
        world.Received(oldOnly).Should().Equal(outPacket);
        world.Received(oldOnlyCorner).Should().Equal(outPacket);
        world.Received(newOnly).Should().Equal(inPacket);
        world.Received(newOnlyCorner).Should().Equal(inPacket);
        world.Received(bothAtOrigin).Should().BeEmpty();
        world.Received(bothDiagonal).Should().BeEmpty();
    }

    [Fact]
    public void StayingInsideTheRegionReportsNoShift()
    {
        var world = new InterestWorld();
        var npc = world.Spawn(At(2), At(2));

        npc.X = At(2) + 1;

        world.Sessions.Regions.UpdateNpcRegion(npc).Should().BeNull();
    }

    [Fact]
    public async Task AWalkingNpcIsSentOutToOldViewersAndInToNewOnes()
    {
        var world = new InterestWorld();
        var oldOnly = world.Join(1, At(1), At(2));
        var both = world.Join(2, At(2), At(2));
        var newOnly = world.Join(3, At(4), At(2));
        var npc = world.Spawn(3 * Span - 0.2f, At(2));
        var movement = new NpcAiMovementService(
            world.Sessions, Substitute.For<INpcAiTargetingService>(), world.Fanout,
            Substitute.For<ILogger<NpcAiMovementService>>());

        await movement.MoveTowardPointAsync(npc, 3 * Span + Middle, At(2), nowTicks: 0);

        npc.RegionX.Should().Be(3);
        InOutOf(world.Received(oldOnly)).Should().Equal((byte)InOutType.Out);
        InOutOf(world.Received(newOnly)).Should().Equal((byte)InOutType.In);
        world.Received(newOnly).Select(packet => packet.GetOpcode())
            .Should().Equal((byte)GameOpcodes.GS_NPC_INOUT, (byte)GameOpcodes.GS_NPC_MOVE);
        InOutOf(world.Received(both)).Should().BeEmpty();
        world.NpcMovesOf(both, npc).Should().ContainSingle();
        world.NpcMovesOf(oldOnly, npc).Should().BeEmpty();
    }

    [Fact]
    public async Task ARespawnFarFromTheCorpseClearsItForViewersWhoLoseIt()
    {
        var world = new InterestWorld();
        var corpseWatcher = world.Join(1, At(0), At(2));
        var spawnWatcher = world.Join(2, At(4), At(2));
        var npc = world.Spawn(At(4), At(2));
        npc.X = At(1);
        world.Sessions.Regions.UpdateNpcRegion(npc);
        npc.ApplyDamage(InterestWorld.FullHp);
        npc.DeathTimeTicks = 1;
        npc.RespawnDelayMs = 0;
        world.Forget(corpseWatcher);
        world.Forget(spawnWatcher);
        var respawns = new NpcRespawnService(world.Sessions, new SummonQuota(world.Sessions, world.Clock),
            Substitute.For<INpcLifecycleService>(), Substitute.For<ILogger<NpcRespawnService>>());

        await respawns.TickAsync();

        InOutOf(world.Received(corpseWatcher)).Should().Equal((byte)InOutType.Out);
        InOutOf(world.Received(spawnWatcher)).Should().Equal((byte)InOutType.In);
    }

    private static float At(int region) => region * Span + Middle;

    private static List<byte> InOutOf(IEnumerable<Packet> packets)
    {
        var types = new List<byte>();
        foreach (var packet in packets.Where(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_NPC_INOUT))
        {
            packet.ResetOffset();
            types.Add(packet.ReadByte());
        }

        return types;
    }
}
