using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Common.Infrastructure.Persistence;
using LibreKO.Game.Catalog;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class CatalogRemapFlowTests : EconomyTestBase
{
    private const int Sword = 120010000;
    private const int Potion = 389010000;
    private const int RetailSword = 120050000;
    private const int RetailTrinket = 390001000;
    private const short DropGroup = 750;
    private const int MakeItemGroup = 1_203;
    private const int GuaranteedRate = 10000;
    private const int SellingGroup = 255_000;
    private const byte AdminPanelGiveItem = 4;
    private const short GiveCount = 1;
    private const int PusEntry = 1;
    private const int RetiredPusEntry = 2;
    private const int PusPrice = 10;

    private static readonly TestItemRemap Remap = new(new Dictionary<int, int>
    {
        [RetailSword] = Sword,
        [RetailTrinket] = 0,
    });

    [Fact]
    public async Task AMonsterWhosePoolIsAllRetiredDropsNothing()
    {
        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetNpcItem(DropGroup, true).Returns(new NpcItemData
            {
                Index = DropGroup, IsMonster = true, Item1 = MakeItemGroup, Percent1 = GuaranteedRate,
            });
            gameData.MakeItemGroupTable.Returns(new Dictionary<int, int[]>
            {
                [MakeItemGroup] = Remap.RemapPool([RetailTrinket]),
            });
        });
        var killer = Player(provider, 9401, out var sent);
        var npc = new NpcInstance
        {
            UniqueId = 10_601, NpcId = 750, ZoneId = Zone, X = StandX, Z = StandZ, IsMonster = true,
            DropItemGroup = DropGroup,
        };
        npc.DamageMap[killer.CharacterId] = 10;
        npc.TopDamagerCharId = killer.CharacterId;

        await provider.GetRequiredService<ICombatRewardService>().AwardNpcKillAsync(npc, killer);

        Last(sent, GameOpcodes.GS_ITEM_DROP).Should().BeNull();
    }

    [Fact]
    public async Task AMonsterDropsTheReplacementOfARemappedItem()
    {
        var row = new NpcItemData { Index = DropGroup, IsMonster = true, Item1 = RetailSword, Percent1 = GuaranteedRate };
        Remap.RemapDrops([row]);
        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetNpcItem(DropGroup, true).Returns(row);
            gameData.GetItem(Sword).Returns(new ItemData { Num = Sword });
        });
        var killer = Player(provider, 9402, out var sent);
        var npc = new NpcInstance
        {
            UniqueId = 10_602, NpcId = 750, ZoneId = Zone, X = StandX, Z = StandZ, IsMonster = true,
            DropItemGroup = DropGroup,
        };
        npc.DamageMap[killer.CharacterId] = 10;
        npc.TopDamagerCharId = killer.CharacterId;

        await provider.GetRequiredService<ICombatRewardService>().AwardNpcKillAsync(npc, killer);

        var drop = Last(sent, GameOpcodes.GS_ITEM_DROP)!;
        drop.ReadInt();
        provider.GetRequiredService<SessionManager>().Regions.GetBundle(drop.ReadInt())!
            .Items.Select(item => item.ItemId).Should().Equal(Sword);
    }

    [Theory]
    [InlineData(NpcData.TypeTradeMerchant, GameOpcodes.GS_TRADE_NPC)]
    [InlineData(NpcData.TypeRepairMerchant, GameOpcodes.GS_REPAIR_NPC)]
    public async Task OpeningAShopSendsTheServersList(byte npcType, GameOpcodes opcode)
    {
        IReadOnlyList<SellingGroupItemData> listed =
        [
            new() { SellingGroup = SellingGroup, Line = 0, Index = 1, ItemId = Sword },
            new() { SellingGroup = SellingGroup, Line = 2, Index = 0, ItemId = Potion },
        ];
        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetNpc(Arg.Any<int>(), Arg.Any<bool>())
                .Returns(new NpcData { NpcType = npcType, SellingGroup = SellingGroup });
            gameData.GetSellingGroupItems(SellingGroup).Returns(listed);
        });
        var player = Player(provider, 9403, out var sent);
        var npc = Npc(provider, npcType, SellingGroup);

        var packet = new Packet(GameOpcodes.GS_NPC_EVENT);
        packet.WriteByte(0);
        packet.WriteInt(npc.UniqueId);
        await provider.GetRequiredService<IQuestNpcInteractionService>().HandleNpcEventAsync(player.Client, packet);

        var shop = Last(sent, opcode)!;
        shop.ReadInt().Should().Be(SellingGroup);
        shop.ReadUShort().Should().Be(2);
        (shop.ReadByte(), shop.ReadByte(), shop.ReadInt()).Should().Be(((byte)0, (byte)1, Sword));
        (shop.ReadByte(), shop.ReadByte(), shop.ReadInt()).Should().Be(((byte)2, (byte)0, Potion));
        shop.RemainingBytes.Should().Be(0);
    }

    [Fact]
    public void TheShopPacketCarriesEveryEntry()
    {
        var packet = NpcServicePacketWriter.TradeNpc(SellingGroup,
        [
            new NpcServicePacketWriter.ShopEntry(0, 1, Sword),
            new NpcServicePacketWriter.ShopEntry(3, 7, Potion),
        ]);

        packet.GetOpcode().Should().Be((byte)GameOpcodes.GS_TRADE_NPC);
        packet.ReadInt().Should().Be(SellingGroup);
        packet.ReadUShort().Should().Be(2);
        packet.ReadByte().Should().Be(0);
        packet.ReadByte().Should().Be(1);
        packet.ReadInt().Should().Be(Sword);
        packet.ReadByte().Should().Be(3);
        packet.ReadByte().Should().Be(7);
        packet.ReadInt().Should().Be(Potion);
        packet.RemainingBytes.Should().Be(0);
    }

    [Theory]
    [InlineData(RetailSword)]
    [InlineData(RetailTrinket)]
    public async Task TheGmPanelRefusesARemovedItemAndSaysWhy(int itemId)
    {
        using var provider = RemappedProvider();
        var gm = Player(provider, 9404, out var sent);
        gm.IsGM = true;

        var packet = new Packet(GameOpcodes.GS_ADMIN_PANEL);
        packet.WriteByte(AdminPanelGiveItem);
        packet.WriteInt(itemId);
        packet.WriteShort(GiveCount);
        await provider.GetRequiredService<IAdminPanelPacketCoordinator>().HandleAsync(gm.Client, packet);

        var reply = Last(sent, GameOpcodes.GS_ADMIN_PANEL)!;
        var sub = reply.ReadByte();
        reply.GetData().Should().Equal(
            AdminPanelPacketWriter.Result(sub, false, RemovedItemNotice.For(Remap, itemId)!).GetData());
        TotalHeld(gm, itemId).Should().Be(0);
        TotalHeld(gm, Sword).Should().Be(0);
    }

    [Fact]
    public async Task TheGiveCommandRefusesARemovedItemAndSaysWhy()
    {
        using var provider = RemappedProvider();
        var gm = Player(provider, 9405, out var sent);
        gm.IsGM = true;

        await provider.GetRequiredService<IAdminPacketCoordinator>().HandleGmCommandAsync(gm, $"+give {RetailSword}");

        Last(sent, GameOpcodes.GS_CHAT)!.GetData().Should().Equal(
            ChatPacketWriter.SystemNotice((byte)gm.Nation, RemovedItemNotice.For(Remap, RetailSword)!).GetData());
        TotalHeld(gm, Sword).Should().Be(0);
    }

    [Fact]
    public async Task ThePowerUpStoreHidesItemsTheGameDoesNotHave()
    {
        using var provider = CreateProvider(db =>
        {
            db.PusItems.Add(new PusItemData { Id = PusEntry, ItemId = Sword, Price = PusPrice });
            db.PusItems.Add(new PusItemData { Id = RetiredPusEntry, ItemId = RetailTrinket, Price = PusPrice });
        }, gameData => gameData.GetItem(Sword).Returns(new ItemData { Num = Sword }));
        var player = Player(provider, 9406, out var sent);

        await provider.GetRequiredService<IShoppingMallStoreService>().HandleOpenAsync(player);

        var listed = sent.Select(packet => packet.GetData()).ToList();
        listed.Should().Contain(data => PacketBytes.ContainsInt(data, Sword));
        listed.Should().NotContain(data => PacketBytes.ContainsInt(data, RetailTrinket));
    }

    private static ServiceProvider RemappedProvider() => CreateProvider(
        _ => { },
        gameData => gameData.GetItem(Sword).Returns(new ItemData { Num = Sword }),
        configureServices: services => services.AddSingleton<IItemRemap>(Remap));
}
