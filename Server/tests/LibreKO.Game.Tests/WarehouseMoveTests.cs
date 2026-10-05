using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class WarehouseMoveTests : GameTestBase
{
    private const byte MoveSub = 4;
    private const int ItemId = 156210000;
    private const int PageSize = 24;
    private const byte Moradon = 21;
    private const float Stand = 100f;

    [Fact]
    public async Task AMoveWithoutADestinationPageStaysOnTheSourcePage()
    {
        var session = await Move(srcPage: 0, srcCell: 0, dstCell: 3, dstPage: null);
        session.Warehouse[3].ItemId.Should().Be(ItemId);
        session.Warehouse[0].IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task AMoveCanCrossToAnotherPage()
    {
        var session = await Move(srcPage: 0, srcCell: 0, dstCell: 3, dstPage: 1);
        session.Warehouse[PageSize + 3].ItemId.Should().Be(ItemId);
        session.Warehouse[0].IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task AMoveOntoATakenCellIsRefused()
    {
        var session = await Move(srcPage: 0, srcCell: 0, dstCell: 1, dstPage: 0, occupyDestination: true);
        session.Warehouse[0].ItemId.Should().Be(ItemId);
    }

    [Theory]
    [InlineData(EntityNation.Karus, true)]
    [InlineData(EntityNation.ElMorad, false)]
    public async Task AnEnemyNationKeeperDoesNotOpenTheWarehouse(EntityNation keeperNation, bool moved)
    {
        var session = await Move(srcPage: 0, srcCell: 0, dstCell: 3, dstPage: 0,
            zone: (byte)ZoneId.ElMoradCamp1, keeperNation: keeperNation);
        session.Warehouse[3].ItemId.Should().Be(moved ? ItemId : 0);
        session.Warehouse[0].ItemId.Should().Be(moved ? 0 : ItemId);
    }

    private async Task<UserSession> Move(byte srcPage, byte srcCell, byte dstCell, byte? dstPage, bool occupyDestination = false,
        byte zone = Moradon, EntityNation keeperNation = EntityNation.All)
    {
        using var provider = CreateProvider(_ => { }, gameData =>
            gameData.GetItem(ItemId).Returns(new ItemData { Num = ItemId, Countable = 0, Duration = 50 }));

        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        client.SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var sessions = provider.GetRequiredService<SessionManager>();
        var session = sessions.CreateSession(client, characterId: 73, accountId: 83);
        session.ZoneId = zone;
        session.Nation = AccountNation.Karus;
        session.X = Stand;
        session.Z = Stand;
        var keeper = sessions.Regions.SpawnNpc(new NpcInstance
        {
            NpcId = 1000, NpcType = NpcData.TypeWarehouse, ZoneId = zone, X = Stand, Z = Stand, MaxHp = 1, Hp = 1,
            Nation = keeperNation,
        });
        int source = srcPage * PageSize + srcCell;
        session.Warehouse[source].ItemId = ItemId;
        session.Warehouse[source].Count = 1;
        session.Warehouse[source].Durability = 50;
        if (occupyDestination)
        {
            int taken = (dstPage ?? srcPage) * PageSize + dstCell;
            session.Warehouse[taken].ItemId = ItemId + 1;
            session.Warehouse[taken].Count = 1;
        }

        var packet = new Packet(GameOpcodes.GS_WAREHOUSE);
        packet.WriteByte(MoveSub);
        packet.WriteInt(keeper.UniqueId);
        packet.WriteInt(ItemId);
        packet.WriteByte(srcPage);
        packet.WriteByte(srcCell);
        packet.WriteByte(dstCell);
        if (dstPage is { } page) packet.WriteByte(page);
        await provider.GetRequiredService<IWarehousePacketCoordinator>().HandleAsync(client, packet);
        return session;
    }
}
