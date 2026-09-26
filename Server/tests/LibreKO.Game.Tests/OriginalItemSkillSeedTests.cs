using System.Reflection;
using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Persistence;
using LibreKO.Common.Infrastructure.Persistence.Seed;
using LibreKO.Common.Infrastructure.Persistence.Seed.Entities;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class SeededGameData : IAsyncLifetime
{
    public AppDbContext Db { get; } = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"SeededGameData_{Guid.NewGuid():N}")
        .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning))
        .Options);

    public async Task InitializeAsync()
    {
        var runner = new GameDataSeedRunner(
            new DataSeeder(Db, NullLogger<DataSeeder>.Instance), NullLogger<GameDataSeedRunner>.Instance);
        await runner.SeedAllAsync();
        Db.ChangeTracker.Clear();
    }

    public Task DisposeAsync() => Db.DisposeAsync().AsTask();
}

public class OriginalItemSkillSeedTests(SeededGameData seeded) : IClassFixture<SeededGameData>
{
    private const int FirstMonsterSkill = 800000;
    private const int LastMonsterSkill = 800999;
    private const int FirstItemSkill = 490000;
    private const int LastItemSkill = 490999;
    private const byte StorePremiumType = StoreSettings.PremiumType;
    private const int SetRaceFirst = 100;
    private const int SetIndexPerRace = 10000;

    private AppDbContext Db => seeded.Db;

    private HashSet<int> ItemIds => [.. Db.Items.AsNoTracking().Select(item => item.Num)];

    private HashSet<int> MagicIds => [.. Db.Magic.AsNoTracking().Select(magic => magic.Id)];

    private static ContentCatalog Catalog() =>
        ContentCatalog.Load(Path.Combine(AppContext.BaseDirectory, ContentCatalogSettings.DefaultDirectory));

    [Fact]
    public void TheItemTableHoldsExactlyTheCatalogItems()
    {
        var catalog = Catalog();

        ItemIds.Should().BeEquivalentTo(catalog.ItemIds);
        Db.Items.AsNoTracking().Should().OnlyContain(item => item.Name.Length > 0 && item.Description.Length > 0);
    }

    [Fact]
    public void TheMagicTableHoldsTheCatalogMonsterAndItemSkillsOnly()
    {
        var catalog = Catalog();
        var magic = MagicIds;

        magic.Should().Contain(catalog.Skills.Keys);
        magic.Except(catalog.Skills.Keys).Should().OnlyContain(id => IsMonsterOrItemSkill(id));
        magic.Should().Contain(id => id >= FirstMonsterSkill && id <= LastMonsterSkill);
        Db.Magic.AsNoTracking().Should().OnlyContain(row => row.EnName.Length > 0 && row.Description.Length > 0);
    }

    [Fact]
    public void EveryMagicRowHasTheTypeRowsItsTypesNeed()
    {
        var tables = new Dictionary<MagicSkillType, HashSet<int>>
        {
            [MagicSkillType.Melee] = [.. Db.MagicType1.AsNoTracking().Select(row => row.Id)],
            [MagicSkillType.Ranged] = [.. Db.MagicType2.AsNoTracking().Select(row => row.Id)],
            [MagicSkillType.OverTime] = [.. Db.MagicType3.AsNoTracking().Select(row => row.Id)],
            [MagicSkillType.Buff] = [.. Db.MagicType4.AsNoTracking().Select(row => row.Id)],
            [MagicSkillType.Special] = [.. Db.MagicType5.AsNoTracking().Select(row => row.Id)],
            [MagicSkillType.Transform] = [.. Db.MagicType6.AsNoTracking().Select(row => row.Id)],
            [MagicSkillType.Area] = [.. Db.MagicType7.AsNoTracking().Select(row => row.Id)],
            [MagicSkillType.Warp] = [.. Db.MagicType8.AsNoTracking().Select(row => row.Id)],
            [MagicSkillType.Stealth] = [.. Db.MagicType9.AsNoTracking().Select(row => row.Id)],
        };
        var magic = Db.Magic.AsNoTracking().ToList();

        foreach (var row in magic)
        {
            foreach (var type in new[] { row.PrimaryType, row.SecondaryType }.Where(type => type != MagicSkillType.None))
                tables[type].Should().Contain(row.Id, $"skill {row.Id} is of type {type}");
        }

        var ids = magic.Select(row => row.Id).ToHashSet();
        tables.Values.SelectMany(table => table).Should().OnlyContain(id => ids.Contains(id), "a type row needs its skill");
    }

    [Fact]
    public void ItemsAndTheirSkillsPointAtEachOther()
    {
        var items = Db.Items.AsNoTracking().ToDictionary(item => item.Num);
        var magic = Db.Magic.AsNoTracking().ToDictionary(row => row.Id);

        foreach (var item in items.Values.Where(item => item.Effect1 != 0))
            magic.Should().ContainKey(item.Effect1).WhoseValue.UseItem.Should().Be(item.Num);

        foreach (var row in magic.Values.Where(row => row.UseItem != 0))
            items.Should().ContainKey(row.UseItem, $"skill {row.Id} consumes it");
    }

    [Fact]
    public void UpgradesSetsShopsAndPoolsNameOnlyShippedItems()
    {
        var items = ItemIds;

        Db.ItemUpgradeRecipes.AsNoTracking().Should().NotBeEmpty().And.OnlyContain(row =>
            items.Contains(row.OriginNumber) && items.Contains(row.NewNumber) && items.Contains(row.RequiredItem));
        Db.ItemUpgradeSettings.AsNoTracking().Should().NotBeEmpty().And.OnlyContain(row =>
            items.Contains(row.ReqItem1) && (row.ReqItem2 == 0 || items.Contains(row.ReqItem2)));
        new SellingGroupItemSeed().GetSeedData().Should().NotBeEmpty().And.OnlyContain(row => items.Contains(row.ItemId));
        Db.MakeItemGroups.AsNoTracking().ToList().SelectMany(group => group.GetItems())
            .Should().NotBeEmpty().And.OnlyContain(id => items.Contains(id));
        new MiningFishingItemSeed().GetSeedData().Should().OnlyContain(row => items.Contains(row.GiveItemNum));
        new MiningExchangeSeed().GetSeedData().Should().OnlyContain(row =>
            items.Contains(row.OriginItemNum) && items.Contains(row.GiveItemNum));
        Db.AttendanceRewards.AsNoTracking().Should().OnlyContain(row => items.Contains(row.ItemId));
        Db.ItemOps.AsNoTracking().Should().BeEmpty();
        Db.ItemUpgrades.AsNoTracking().Should().BeEmpty();
    }

    [Fact]
    public void EveryArmourSetRowBelongsToAShippedSetAndEverySetGrantsABonus()
    {
        var races = Db.Items.AsNoTracking().Where(item => item.Race >= SetRaceFirst).Select(item => (int)item.Race)
            .Distinct().ToHashSet();
        var sets = Db.SetItems.AsNoTracking().ToList();

        races.Should().NotBeEmpty();
        sets.Should().OnlyContain(row => races.Contains(row.SetIndex / SetIndexPerRace));
        races.Should().OnlyContain(race => sets.Any(row => row.SetIndex / SetIndexPerRace == race));
        sets.Should().OnlyContain(row => row.HPBonus > 0);
    }

    [Fact]
    public void OnlyTheStorePremiumRemains()
    {
        Db.PremiumItems.AsNoTracking().Select(row => row.Type).Should().Equal(StorePremiumType);
    }

    [Fact]
    public void TheCatalogFilterFindsEveryRowItReshapesAndChangesNothing()
    {
        var settings = new GameServerSettings();
        settings.Catalog.Enabled = true;
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(AppContext.BaseDirectory);
        var filter = new CatalogContentFilter(Options.Create(settings), environment, NullLogger<CatalogContentFilter>.Instance);

        var items = Db.Items.AsNoTracking().ToDictionary(item => item.Num);
        filter.FilterItems(items).Keys.Should().BeEquivalentTo(items.Keys);

        ShouldMatch(filter.FilterMagic(Db.Magic.AsNoTracking().ToDictionary(row => row.Id)), Db.Magic);
        ShouldMatch(filter.FilterStrikes(Db.MagicType1.AsNoTracking().ToDictionary(row => row.Id)), Db.MagicType1);
        ShouldMatch(filter.FilterVolleys(Db.MagicType2.AsNoTracking().ToDictionary(row => row.Id)), Db.MagicType2);
        ShouldMatch(filter.FilterOverTime(Db.MagicType3.AsNoTracking().ToDictionary(row => row.Id)), Db.MagicType3);
        ShouldMatch(filter.FilterBuffs(Db.MagicType4.AsNoTracking().ToDictionary(row => row.Id)), Db.MagicType4);
        ShouldMatch(filter.FilterStealth(Db.MagicType9.AsNoTracking().ToDictionary(row => row.Id)), Db.MagicType9);
    }

    private static bool IsMonsterOrItemSkill(int id) =>
        id is >= FirstMonsterSkill and <= LastMonsterSkill or >= FirstItemSkill and <= LastItemSkill;

    private static void ShouldMatch<T>(IReadOnlyDictionary<int, T> filtered, IQueryable<T> seeded) where T : class
    {
        var properties = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.CanWrite)
            .ToArray();
        var rows = seeded.AsNoTracking().ToList();

        filtered.Should().HaveCount(rows.Count);
        foreach (var row in rows)
        {
            var id = (int)typeof(T).GetProperty("Id")!.GetValue(row)!;
            foreach (var property in properties)
                property.GetValue(filtered[id]).Should().Be(property.GetValue(row), $"{typeof(T).Name} {id}.{property.Name}");
        }
    }
}
