using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Infrastructure.Persistence;
using LibreKO.Common.Infrastructure.Persistence.Seed;
using LibreKO.Common.Infrastructure.Persistence.Seed.Entities;
using LibreKO.Game.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibreKO.Game.Tests;

public class OriginalContentSeedTests
{
    private const int FirstMonsterId = 16101;
    private const int LastMonsterId = 16999;
    private const int FirstTownNpcId = 19100;
    private const int LastTownNpcId = 19499;
    private const float SpotToleranceMetres = 1f;
    private const int KarusNation = 1;
    private const int ElMoradNation = 2;
    private const string KarusPrefix = "karus_";
    private const string ElMoradPrefix = "elmorad_";
    private static readonly string[] RepoRoot = ["..", "..", ".."];
    private static readonly string[] DesignPath = ["Tools", "ContentForge", "zones", "design.json"];
    private static readonly string[] CatalogPath = ["Server", "LibreKO.Game", "Seed", "Catalog"];

    [Fact]
    public async Task TheRealSeedTablesSeedAndReferToEachOther()
    {
        await using var db = await SeededAsync();
        var npcs = await db.Npcs.ToListAsync();
        var monsters = npcs.Where(npc => npc.IsMonster).ToDictionary(npc => npc.Id);
        var people = npcs.Where(npc => !npc.IsMonster).ToDictionary(npc => npc.Id);
        var positions = await db.NpcPositions.ToListAsync();
        var drops = await db.NpcItems.ToListAsync();

        monsters.Keys.Should().OnlyContain(id => id >= FirstMonsterId && id <= LastMonsterId);
        people.Keys.Should().OnlyContain(id => id >= FirstTownNpcId && id <= LastTownNpcId);
        positions.Should().NotBeEmpty();
        positions.Should().OnlyContain(position => position.ActType < NpcPosData.NpcSpawnActTypeBase
            ? monsters.ContainsKey(position.NpcId)
            : people.ContainsKey(position.NpcId));

        var tables = drops.Where(drop => drop.IsMonster).ToDictionary(drop => drop.Index);
        monsters.Values.Should().OnlyContain(monster => tables.ContainsKey(monster.ItemGroup) && tables[monster.ItemGroup].HasAnyDrop);

        var catalog = ContentCatalog.Load(Path.Combine(Root(), Path.Combine(CatalogPath)));
        drops.SelectMany(drop => drop.GetDrops()).Where(drop => drop.ItemId > 0)
            .Should().OnlyContain(drop => catalog.ItemIds.Contains(drop.ItemId) && drop.Percent > 0);
        (await db.RewardQuestItems.ToListAsync()).Should().OnlyContain(item => catalog.ItemIds.Contains(item.ItemId));
        (await db.RewardQuestRewards.ToListAsync()).Where(reward => reward.ItemId > 0)
            .Should().OnlyContain(reward => catalog.ItemIds.Contains(reward.ItemId));
        (await db.RewardQuestTargets.ToListAsync()).Should().OnlyContain(target => monsters.ContainsKey(target.NpcId));
    }

    [Fact]
    public async Task EveryDesignZoneHasItsZoneStartAndHomeRows()
    {
        await using var db = await SeededAsync();
        var zones = await db.ZoneInfos.ToDictionaryAsync(zone => zone.ZoneNo);
        var starts = await db.StartPositions.ToDictionaryAsync(start => start.ZoneId);
        var homes = await db.Homes.ToListAsync();

        foreach (var zone in DesignZones())
        {
            var stem = zone.GetProperty("stem").GetString();
            foreach (var id in ZoneIds(zone))
            {
                zones.Should().ContainKey(id);
                zones[id].SmdName.Should().Be($"{stem}.zmap");
                starts.Should().ContainKey(id);
            }
        }

        zones.Keys.Should().BeEquivalentTo(DesignZones().SelectMany(ZoneIds));
        homes.Select(home => (int)home.Nation).Order().Should().Equal(KarusNation, ElMoradNation);
    }

    [Fact]
    public async Task EveryTownSpotInTheDesignHasItsNpc()
    {
        await using var db = await SeededAsync();
        var people = (await db.Npcs.ToListAsync()).Where(npc => !npc.IsMonster).Select(npc => npc.Id).ToHashSet();
        var positions = (await db.NpcPositions.ToListAsync())
            .Where(position => position.ActType >= NpcPosData.NpcSpawnActTypeBase && people.Contains(position.NpcId))
            .ToList();

        foreach (var zone in DesignZones())
        {
            var ids = ZoneIds(zone).ToList();
            foreach (var spot in zone.GetProperty("npcSpots").EnumerateObject())
            {
                var at = spot.Value.EnumerateArray().Select(value => value.GetSingle()).ToArray();
                var zoneId = spot.Name.StartsWith(ElMoradPrefix) && ids.Count > 1 ? ids[1] : ids[0];
                if (spot.Name.StartsWith(KarusPrefix))
                    zoneId = ids[0];
                positions.Should().Contain(position => position.ZoneId == zoneId
                    && MathF.Abs(position.LeftX - at[0]) <= SpotToleranceMetres
                    && MathF.Abs(position.TopZ - at[1]) <= SpotToleranceMetres,
                    $"{spot.Name} of zone {zoneId} needs its NPC");
            }
        }
    }

    [Fact]
    public async Task ReseedingRemovesNpcsThatLeftTheTable()
    {
        await using var db = NewContext();
        db.Npcs.Add(new NpcData { Id = FirstMonsterId - 1, IsMonster = true, Name = "Stale" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await new DataSeeder(db, NullLogger<DataSeeder>.Instance).SeedEntityAsync(new NpcSeed(), force: true);

        (await db.Npcs.AnyAsync(npc => npc.Id == FirstMonsterId - 1)).Should().BeFalse();
        (await db.Npcs.AnyAsync()).Should().BeTrue();
    }

    private static async Task<AppDbContext> SeededAsync()
    {
        var db = NewContext();
        var seeder = new DataSeeder(db, NullLogger<DataSeeder>.Instance);
        await seeder.SeedEntityAsync(new NpcSeed());
        await seeder.SeedEntityAsync(new NpcPosSeed());
        await seeder.SeedEntityAsync(new NpcItemSeed());
        await seeder.SeedEntityAsync(new ZoneInfoSeed());
        await seeder.SeedEntityAsync(new StartPositionSeed());
        await seeder.SeedEntityAsync(new HomeSeed());
        await seeder.SeedEntityAsync(new RewardQuestSeed());
        await seeder.SeedEntityAsync(new RewardQuestTargetSeed());
        await seeder.SeedEntityAsync(new RewardQuestItemSeed());
        await seeder.SeedEntityAsync(new RewardQuestRewardSeed());
        return db;
    }

    private static AppDbContext NewContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning))
        .Options);

    private static IEnumerable<short> ZoneIds(JsonElement zone) =>
        zone.GetProperty("ids").EnumerateArray().Select(id => (short)id.GetInt32());

    private static List<JsonElement> DesignZones()
    {
        using var design = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), Path.Combine(DesignPath))));
        return [.. design.RootElement.GetProperty("zones").EnumerateArray().Select(zone => zone.Clone())];
    }

    private static string Root([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine([Path.GetDirectoryName(source)!, .. RepoRoot]));
}
