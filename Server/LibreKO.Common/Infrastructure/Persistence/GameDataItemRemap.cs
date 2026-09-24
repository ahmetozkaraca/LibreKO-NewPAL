using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;

namespace LibreKO.Common.Infrastructure.Persistence;

public static class GameDataItemRemap
{
    public static int Required(this IItemRemap remap, int itemId)
    {
        var kept = remap.Resolve(itemId);
        return kept == 0 ? itemId : kept;
    }

    public static void RemapDrops(this IItemRemap remap, IEnumerable<NpcItemData> rows)
    {
        foreach (var row in rows)
        {
            row.Item1 = Drop(remap, row.Item1);
            row.Item2 = Drop(remap, row.Item2);
            row.Item3 = Drop(remap, row.Item3);
            row.Item4 = Drop(remap, row.Item4);
            row.Item5 = Drop(remap, row.Item5);
            row.Item6 = Drop(remap, row.Item6);
            row.Item7 = Drop(remap, row.Item7);
        }
    }

    public static int[] RemapPool(this IItemRemap remap, IEnumerable<int> items) =>
        [.. items.Select(remap.Resolve).Where(itemId => itemId != 0)];

    public static List<SellingGroupItemData> RemapShops(this IItemRemap remap, IEnumerable<SellingGroupItemData> rows)
    {
        var listed = new HashSet<(int SellingGroup, int ItemId)>();
        var kept = new List<SellingGroupItemData>();
        foreach (var row in rows.OrderBy(row => row.SellingGroup).ThenBy(row => row.Line).ThenBy(row => row.Index))
        {
            var itemId = remap.Resolve(row.ItemId);
            if (Removed(row.ItemId, itemId))
                continue;

            row.ItemId = itemId;
            if (listed.Add((row.SellingGroup, row.ItemId)))
                kept.Add(row);
        }

        return kept;
    }

    public static List<MiningExchangeData> RemapMiningExchanges(
        this IItemRemap remap, IEnumerable<MiningExchangeData> rows)
    {
        var kept = new List<MiningExchangeData>();
        foreach (var row in rows)
        {
            var give = remap.Resolve(row.GiveItemNum);
            if (Removed(row.GiveItemNum, give))
                continue;

            row.OriginItemNum = remap.Required(row.OriginItemNum);
            row.GiveItemNum = give;
            kept.Add(row);
        }

        return kept;
    }

    public static void RemapGatherRewards(this IItemRemap remap, IEnumerable<MiningFishingItemData> rows)
    {
        foreach (var row in rows)
            row.GiveItemNum = remap.Resolve(row.GiveItemNum);
    }

    public static void RemapExchanges(this IItemRemap remap, IEnumerable<ItemExchangeData> rows)
    {
        foreach (var row in rows)
        {
            var offered = row.GetExchangeItems().Any(entry => entry.itemId != 0);
            (row.ExchangeItem1, row.ExchangeCount1) = Reward(remap, row.ExchangeItem1, row.ExchangeCount1);
            (row.ExchangeItem2, row.ExchangeCount2) = Reward(remap, row.ExchangeItem2, row.ExchangeCount2);
            (row.ExchangeItem3, row.ExchangeCount3) = Reward(remap, row.ExchangeItem3, row.ExchangeCount3);
            (row.ExchangeItem4, row.ExchangeCount4) = Reward(remap, row.ExchangeItem4, row.ExchangeCount4);
            (row.ExchangeItem5, row.ExchangeCount5) = Reward(remap, row.ExchangeItem5, row.ExchangeCount5);
            var emptied = offered && row.GetExchangeItems().All(entry => entry.itemId == 0);
            (row.OriginItem1, row.OriginCount1) = Origin(remap, row.OriginItem1, row.OriginCount1, emptied);
            (row.OriginItem2, row.OriginCount2) = Origin(remap, row.OriginItem2, row.OriginCount2, emptied);
            (row.OriginItem3, row.OriginCount3) = Origin(remap, row.OriginItem3, row.OriginCount3, emptied);
            (row.OriginItem4, row.OriginCount4) = Origin(remap, row.OriginItem4, row.OriginCount4, emptied);
            (row.OriginItem5, row.OriginCount5) = Origin(remap, row.OriginItem5, row.OriginCount5, emptied);
            (row.OriginItem6, row.OriginCount6) = Origin(remap, row.OriginItem6, row.OriginCount6, emptied);
            (row.OriginItem7, row.OriginCount7) = Origin(remap, row.OriginItem7, row.OriginCount7, emptied);
            (row.OriginItem8, row.OriginCount8) = Origin(remap, row.OriginItem8, row.OriginCount8, emptied);
            (row.OriginItem9, row.OriginCount9) = Origin(remap, row.OriginItem9, row.OriginCount9, emptied);
            (row.OriginItem10, row.OriginCount10) = Origin(remap, row.OriginItem10, row.OriginCount10, emptied);
            (row.OriginItem11, row.OriginCount11) = Origin(remap, row.OriginItem11, row.OriginCount11, emptied);
        }
    }

    public static void RemapExchangeBonuses(this IItemRemap remap, IEnumerable<ItemExchangeExpData> rows)
    {
        foreach (var row in rows)
        {
            (row.ExchangeItem1, row.ExchangeCount1) = Reward(remap, row.ExchangeItem1, row.ExchangeCount1);
            (row.ExchangeItem2, row.ExchangeCount2) = Reward(remap, row.ExchangeItem2, row.ExchangeCount2);
            (row.ExchangeItem3, row.ExchangeCount3) = Reward(remap, row.ExchangeItem3, row.ExchangeCount3);
            (row.ExchangeItem4, row.ExchangeCount4) = Reward(remap, row.ExchangeItem4, row.ExchangeCount4);
            (row.ExchangeItem5, row.ExchangeCount5) = Reward(remap, row.ExchangeItem5, row.ExchangeCount5);
        }
    }

    public static List<AttendanceRewardData> RemapAttendance(
        this IItemRemap remap, IEnumerable<AttendanceRewardData> rows) =>
        Granted(remap, rows, row => row.ItemId, (row, itemId) => row.ItemId = itemId);

    public static void RemapAchievements(this IItemRemap remap, IEnumerable<AchievementData> rows)
    {
        foreach (var row in rows)
        {
            var itemId = remap.Resolve(row.RewardItemId);
            if (Removed(row.RewardItemId, itemId))
                row.RewardItemCount = 0;
            row.RewardItemId = itemId;
        }
    }

    public static void RemapRaceObjectives(this IItemRemap remap, IEnumerable<CollectionRaceObjectiveData> rows)
    {
        foreach (var row in rows.Where(row => row.Kind == CollectionRaceObjectiveKind.Item))
            row.TargetId = remap.Required(row.TargetId);
    }

    public static List<CollectionRaceRewardData> RemapRaceRewards(
        this IItemRemap remap, IEnumerable<CollectionRaceRewardData> rows) =>
        Granted(remap, rows, row => row.ItemId, (row, itemId) => row.ItemId = itemId);

    public static void RemapLotteryEvents(this IItemRemap remap, IEnumerable<LotteryEventData> rows)
    {
        foreach (var row in rows)
            row.ReqItemId = remap.Required(row.ReqItemId);
    }

    public static List<LotteryRewardData> RemapLotteryRewards(
        this IItemRemap remap, IEnumerable<LotteryRewardData> rows) =>
        Granted(remap, rows, row => row.ItemId, (row, itemId) => row.ItemId = itemId);

    public static void RemapRewardQuestItems(this IItemRemap remap, IEnumerable<RewardQuestItemData> rows)
    {
        foreach (var row in rows)
            row.ItemId = remap.Required(row.ItemId);
    }

    public static List<RewardQuestRewardData> RemapRewardQuestRewards(
        this IItemRemap remap, IEnumerable<RewardQuestRewardData> rows) =>
        Granted(remap, rows, row => row.Kind == RewardKind.Item, row => row.ItemId,
            (row, itemId) => row.ItemId = itemId);

    public static List<RewardPrizeData> RemapPrizes(this IItemRemap remap, IEnumerable<RewardPrizeData> rows) =>
        Granted(remap, rows, row => row.Kind == RewardKind.Item, row => row.ItemId,
            (row, itemId) => row.ItemId = itemId);

    private static int Drop(IItemRemap remap, int dropValue) =>
        dropValue >= NpcItemData.FirstDirectItem ? remap.Resolve(dropValue) : dropValue;

    private static (int ItemId, int Count) Reward(IItemRemap remap, int itemId, int count)
    {
        var kept = remap.Resolve(itemId);
        return Removed(itemId, kept) ? (0, 0) : (kept, count);
    }

    private static (int ItemId, int Count) Origin(IItemRemap remap, int itemId, int count, bool emptied) =>
        emptied ? (0, 0) : (remap.Required(itemId), count);

    private static bool Removed(int itemId, int kept) => itemId != 0 && kept == 0;

    private static List<T> Granted<T>(
        IItemRemap remap, IEnumerable<T> rows, Func<T, int> itemOf, Action<T, int> setItem) =>
        Granted(remap, rows, _ => true, itemOf, setItem);

    private static List<T> Granted<T>(
        IItemRemap remap, IEnumerable<T> rows, Func<T, bool> carriesItem, Func<T, int> itemOf, Action<T, int> setItem)
    {
        var kept = new List<T>();
        foreach (var row in rows)
        {
            if (carriesItem(row))
            {
                var itemId = remap.Resolve(itemOf(row));
                if (Removed(itemOf(row), itemId))
                    continue;

                setItem(row, itemId);
            }

            kept.Add(row);
        }

        return kept;
    }
}
