using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Infrastructure.Persistence.Seed.Entities;
using LibreKO.Game.World;
using Xunit;

namespace LibreKO.Game.Tests;

public class NpcDropTableTests
{
    private const short SharedGroup = 100;

    private static List<NpcItemData> Seed() => new NpcItemSeed().GetSeedData().ToList();

    [Fact]
    public void TheTwoSidesNoLongerShareAKey()
    {
        var rows = Seed();

        rows.Select(row => (row.Index, row.IsMonster)).Should().OnlyHaveUniqueItems(
            "the drop tables are keyed by index and by which prototype table the row came from");
    }

    [Fact]
    public void EveryDropTableBelongsToAMonster()
    {
        var monsters = new NpcSeed().GetSeedData().Where(npc => npc.IsMonster).Select(npc => (int)npc.ItemGroup).ToHashSet();

        Seed().Should().OnlyContain(row => row.IsMonster && monsters.Contains(row.Index));
    }

    [Fact]
    public void ADropRowOffersSevenSlots()
    {
        var row = new NpcItemData { Item7 = 42, Percent7 = 100 };

        row.GetDrops().Should().HaveCount(NpcItemData.DropSlots);
        row.GetDrops()[6].Should().Be((42, (short)100));
    }

    [Fact]
    public void AMonsterRemembersWhichPrototypeTableItCameFrom()
    {
        var monster = NpcInstance.FromData(
            new NpcData { Id = 1, IsMonster = true, Name = "Worm", ItemGroup = SharedGroup },
            new NpcPosData { Index = 1, ZoneId = 21, NpcId = 1, ActType = 1, NumNPC = 1 },
            1);

        var npc = NpcInstance.FromData(
            new NpcData { Id = 1, IsMonster = false, Name = "Guard", ItemGroup = SharedGroup },
            new NpcPosData { Index = 2, ZoneId = 21, NpcId = 1, ActType = 101, NumNPC = 1 },
            2);

        monster.IsMonster.Should().BeTrue();
        npc.IsMonster.Should().BeFalse();
        monster.DropItemGroup.Should().Be(npc.DropItemGroup, "they share an index; only the side tells them apart");
    }
}
