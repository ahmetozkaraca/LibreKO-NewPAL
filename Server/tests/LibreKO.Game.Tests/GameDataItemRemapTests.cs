using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Persistence;

namespace LibreKO.Game.Tests;

public class GameDataItemRemapTests
{
    private const int Sword = 120010000;
    private const int Potion = 389010000;
    private const int Ore = 399210000;
    private const int RetailSword = 120050000;
    private const int RetailPotion = 389011000;
    private const int RetailTrinket = 390001000;
    private const int RetailOre = 399211000;
    private const int DropGroup = 1_203;
    private const int SellingGroup = 255_000;
    private const int OtherSellingGroup = 101_000;

    private static readonly TestItemRemap Remap = new(new Dictionary<int, int>
    {
        [RetailSword] = Sword,
        [RetailPotion] = Potion,
        [RetailOre] = Ore,
        [RetailTrinket] = 0,
    });

    [Fact]
    public void DirectDropsTakeTheirReplacementAndRetiredOnesDropNothing()
    {
        var row = new NpcItemData { Item1 = RetailSword, Item2 = RetailTrinket, Item3 = DropGroup, Item4 = Potion };

        Remap.RemapDrops([row]);

        row.GetDrops().Select(drop => drop.ItemId).Should().Equal(Sword, 0, DropGroup, Potion, 0, 0, 0);
    }

    [Fact]
    public void ADropPoolKeepsOnlyItemsThatStillExist()
    {
        Remap.RemapPool([RetailSword, RetailTrinket, Potion]).Should().Equal(Sword, Potion);
        Remap.RemapPool([RetailTrinket, RetailTrinket]).Should().BeEmpty();
    }

    [Fact]
    public void AShopListsReplacementsOnceInItsOriginalOrder()
    {
        var rows = new[]
        {
            Listed(SellingGroup, 0, 2, Potion),
            Listed(SellingGroup, 0, 0, RetailTrinket),
            Listed(SellingGroup, 0, 1, RetailSword),
            Listed(SellingGroup, 1, 0, RetailPotion),
            Listed(SellingGroup, 1, 1, Sword),
            Listed(OtherSellingGroup, 0, 0, RetailPotion),
        };

        var kept = Remap.RemapShops(rows);

        kept.Where(row => row.SellingGroup == SellingGroup)
            .Select(row => (row.Line, row.Index, row.ItemId))
            .Should().Equal(((byte)0, (byte)1, Sword), ((byte)0, (byte)2, Potion));
        kept.Single(row => row.SellingGroup == OtherSellingGroup).ItemId.Should().Be(Potion);
    }

    [Fact]
    public void AnExchangeGivesTheReplacementAndStillAsksForWhatCannotBeHad()
    {
        var exchange = new ItemExchangeData
        {
            OriginItem1 = RetailOre, OriginCount1 = 3,
            OriginItem2 = RetailTrinket, OriginCount2 = 1,
            ExchangeItem1 = RetailSword, ExchangeCount1 = 1,
            ExchangeItem2 = RetailTrinket, ExchangeCount2 = 4,
        };

        Remap.RemapExchanges([exchange]);

        exchange.GetOriginItems().Take(2).Should().Equal((Ore, 3), (RetailTrinket, 1));
        exchange.GetExchangeItems().Take(2).Should().Equal((Sword, 1), (0, 0));
    }

    [Fact]
    public void AnExchangeWhoseEveryRewardIsRetiredTakesNothing()
    {
        var exchange = new ItemExchangeData
        {
            OriginItem1 = Ore, OriginCount1 = 3,
            ExchangeItem1 = RetailTrinket, ExchangeCount1 = 1,
        };

        Remap.RemapExchanges([exchange]);

        exchange.GetOriginItems().Should().OnlyContain(entry => entry.itemId == 0 && entry.count == 0);
        exchange.GetExchangeItems().Should().OnlyContain(entry => entry.itemId == 0 && entry.count == 0);
    }

    [Fact]
    public void ExchangeBonusesDropRetiredItems()
    {
        var bonus = new ItemExchangeExpData
        {
            ExchangeItem1 = RetailPotion, ExchangeCount1 = 2, ExchangeItem2 = RetailTrinket, ExchangeCount2 = 1,
        };

        Remap.RemapExchangeBonuses([bonus]);

        bonus.GetExchangeItems().Take(2).Should().Equal((Potion, 2), (0, 0));
    }

    [Fact]
    public void GatheringYieldsTheReplacementAndDropsRetiredRows()
    {
        var gather = new MiningFishingItemData { GiveItemNum = RetailOre };
        var exchanges = new[]
        {
            new MiningExchangeData { OriginItemNum = RetailOre, GiveItemNum = RetailPotion },
            new MiningExchangeData { OriginItemNum = Ore, GiveItemNum = RetailTrinket },
        };

        Remap.RemapGatherRewards([gather]);
        var kept = Remap.RemapMiningExchanges(exchanges);

        gather.GiveItemNum.Should().Be(Ore);
        kept.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new MiningExchangeData { OriginItemNum = Ore, GiveItemNum = Potion });
    }

    [Fact]
    public void RewardTablesGiveReplacementsAndLoseRetiredRows()
    {
        var attendance = Remap.RemapAttendance(
        [
            new AttendanceRewardData { Slot = 1, ItemId = RetailPotion },
            new AttendanceRewardData { Slot = 2, ItemId = RetailTrinket },
        ]);
        var race = Remap.RemapRaceRewards([new CollectionRaceRewardData { ItemId = RetailTrinket }]);
        var lottery = Remap.RemapLotteryRewards([new LotteryRewardData { ItemId = RetailSword }]);
        var achievement = new AchievementData { RewardItemId = RetailTrinket, RewardItemCount = 2 };
        Remap.RemapAchievements([achievement]);

        attendance.Should().ContainSingle().Which.ItemId.Should().Be(Potion);
        race.Should().BeEmpty();
        lottery.Single().ItemId.Should().Be(Sword);
        achievement.RewardItemId.Should().Be(0);
        achievement.RewardItemCount.Should().Be(0);
    }

    [Fact]
    public void OnlyItemPrizesAreRemapped()
    {
        var prizes = Remap.RemapPrizes(
        [
            new RewardPrizeData { Id = 1, Kind = RewardKind.Gold, ItemId = RetailTrinket, Count = 100 },
            new RewardPrizeData { Id = 2, Kind = RewardKind.Item, ItemId = RetailTrinket, Count = 1 },
            new RewardPrizeData { Id = 3, Kind = RewardKind.Item, ItemId = RetailSword, Count = 1 },
        ]);
        var questRewards = Remap.RemapRewardQuestRewards(
        [
            new RewardQuestRewardData { Id = 1, Kind = RewardKind.Experience, Count = 50 },
            new RewardQuestRewardData { Id = 2, Kind = RewardKind.Item, ItemId = RetailPotion, Count = 1 },
        ]);

        prizes.Select(prize => (prize.Id, prize.ItemId)).Should().Equal((1, RetailTrinket), (3, Sword));
        questRewards.Select(reward => reward.ItemId).Should().Equal(0, Potion);
    }

    [Fact]
    public void RequirementsAskForTheReplacementOrKeepTheRetailItem()
    {
        var questItem = new RewardQuestItemData { ItemId = RetailOre };
        var retiredItem = new RewardQuestItemData { ItemId = RetailTrinket };
        var objective = new CollectionRaceObjectiveData { Kind = CollectionRaceObjectiveKind.Item, TargetId = RetailPotion };
        var monster = new CollectionRaceObjectiveData { Kind = CollectionRaceObjectiveKind.Monster, TargetId = RetailTrinket };
        var lottery = new LotteryEventData { ReqItemId = RetailPotion };

        Remap.RemapRewardQuestItems([questItem, retiredItem]);
        Remap.RemapRaceObjectives([objective, monster]);
        Remap.RemapLotteryEvents([lottery]);

        questItem.ItemId.Should().Be(Ore);
        retiredItem.ItemId.Should().Be(RetailTrinket);
        objective.TargetId.Should().Be(Potion);
        monster.TargetId.Should().Be(RetailTrinket);
        lottery.ReqItemId.Should().Be(Potion);
    }

    [Fact]
    public void WithoutACatalogEveryTableIsLeftAsItWas()
    {
        var identity = IdentityItemRemap.Instance;
        var drop = new NpcItemData { Item1 = RetailSword, Item2 = DropGroup };
        var shops = new[] { Listed(SellingGroup, 0, 0, RetailSword), Listed(SellingGroup, 0, 1, 0) };
        var exchange = new ItemExchangeData { OriginCount1 = 2, ExchangeItem1 = RetailTrinket, ExchangeCount1 = 1 };
        var prizes = new[] { new RewardPrizeData { Kind = RewardKind.Item, ItemId = 0 } };

        identity.RemapDrops([drop]);
        var keptShops = identity.RemapShops(shops);
        identity.RemapExchanges([exchange]);

        drop.GetDrops().Take(2).Select(entry => entry.ItemId).Should().Equal(RetailSword, DropGroup);
        keptShops.Should().HaveCount(2);
        exchange.OriginCount1.Should().Be(2);
        exchange.GetExchangeItems()[0].Should().Be((RetailTrinket, 1));
        identity.RemapPrizes(prizes).Should().HaveCount(1);
    }

    private static SellingGroupItemData Listed(int group, byte line, byte index, int itemId) =>
        new() { SellingGroup = group, Line = line, Index = index, ItemId = itemId };
}
