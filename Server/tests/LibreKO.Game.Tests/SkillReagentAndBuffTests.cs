using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using Xunit.Abstractions;

namespace LibreKO.Game.Tests;

public class SkillReagentAndBuffTests(ITestOutputHelper output) : GameTestBase
{
    private const int RendingCut = 101003;
    private const int JointBreaker = 105530;
    private const int RadiantBlow = 111511;
    private const int GapFinder = 107635;
    private const int Weathering = 105610;
    private const int WeatheringPlus = 105640;
    private const short WeatheringResist = 25;
    private const int HobblingStrike = 105520;
    private const int HobblingShot = 107505;
    private const int Arrow = 391010000;
    private const ushort ArrowStack = 500;
    private const int MillisecondsPerTenth = 100;

    private const int ShapeshiftSkill = 500506;
    private const int ShapeshiftCharm = 800900000;
    private const short ShapeshiftModel = 26009;
    private const short ShapeshiftSeconds = 3600;
    private const int DisguiseList = 472001;
    private const int DisguiseSkill = 472250;
    private const int TransformationGem = 379091000;
    private const short DisguiseModel = 2200;
    private const int MasterBuff = 108990;
    private const int MasterStrike = 112990;
    private const short MasterSkillLevel = 2;
    private const int WardingScroll = 379064000;
    private const int RogueToken = 379060000;
    private const int VerdictScroll = 379066000;
    private const int PriestToken = 379062000;
    private const short StrikeHit = 100;

    private static readonly string SeedDirectory = FindSeedDirectory();

    private static string FindSeedDirectory([CallerFilePath] string here = "")
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(here)!);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "LibreKO.Game", "Seed", "Data");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("LibreKO.Game/Seed/Data not found above " + here);
    }

    private static readonly Lazy<Dictionary<int, ItemData>> Items = new(() => LoadRows("Items.json", (ItemData i) => i.Num));

    private static Dictionary<int, T> Load<T>(string file, Func<T, int> key) =>
        typeof(T) == typeof(ItemData) && file == "Items.json"
            ? (Dictionary<int, T>)(object)Items.Value : LoadRows(file, key);

    private static Dictionary<int, T> LoadRows<T>(string file, Func<T, int> key)
    {
        using var stream = File.OpenRead(Path.GetFullPath(Path.Combine(SeedDirectory, file)));
        return JsonSerializer.Deserialize<List<T>>(stream)!.ToDictionary(key);
    }

    private static Dictionary<int, ItemData> ItemsWith(params ItemData[] extra)
    {
        var items = new Dictionary<int, ItemData>(Items.Value);
        foreach (var item in extra)
            items[item.Num] = item;
        return items;
    }

    [Theory]
    [InlineData(RendingCut, "Rending Cut")]
    [InlineData(JointBreaker, "Joint Breaker")]
    [InlineData(RadiantBlow, "Radiant Blow")]
    [InlineData(GapFinder, "Gap Finder")]
    public async Task StrikesDamageAMonsterTwiceInARow(int skillId, string name)
    {
        var magic = Load<MagicData>("Magic.json", m => m.Id);
        var items = Load<ItemData>("Items.json", i => i.Num);
        var row = magic[skillId];

        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType1Table.Returns(Load<MagicType1Data>("MagicType1.json", m => m.Id));
            gameData.MagicType4Table.Returns(Load<MagicType4Data>("MagicType4.json", m => m.Id));
        });

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        var monster = SpawnMonster(sessionManager);
        var execution = provider.GetRequiredService<IMagicExecutionService>();

        const int attemptsPerRound = 8;
        var damage = new int[2];
        for (var cast = 0; cast < 2; cast++)
        {
            for (var attempt = 0; attempt < attemptsPerRound && damage[cast] == 0; attempt++)
            {
                var before = monster.Hp;
                caster.Mp = caster.MaxMp;
                await execution.ExecuteAsync(caster, row, skillId, monster.UniqueId, new int[7], MagicCharge.Prepaid);
                damage[cast] = before - monster.Hp;
            }

            output.WriteLine($"{name} cast {cast + 1}: damage {damage[cast]}");
        }

        damage[0].Should().BeGreaterThan(0, "{0} must damage a monster on its first cast", name);
        damage[1].Should().BeGreaterThan(0, "{0} must still damage a monster on its second cast", name);
    }

    [Fact]
    public async Task WeatheringRaisesEveryResistance()
    {
        var magic = Load<MagicData>("Magic.json", m => m.Id);
        var items = Load<ItemData>("Items.json", i => i.Num);
        var row = magic[Weathering];

        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType4Table.Returns(Load<MagicType4Data>("MagicType4.json", m => m.Id));
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 105, Ac = 1 });
        });

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        var before = caster.Stats.ColdR;

        var execution = provider.GetRequiredService<IMagicExecutionService>();
        await execution.ExecuteAsync(caster, row, Weathering, caster.CharacterId, new int[7], MagicCharge.Prepaid);

        output.WriteLine($"ColdR {before} -> {caster.Stats.ColdR}, buffs {caster.ActiveBuffs.Count}");
        caster.Stats.ColdR.Should().Be((short)(before + WeatheringResist), "Weathering adds its resistance");
        caster.Stats.FireR.Should().Be(WeatheringResist);
    }

    [Fact]
    public async Task HobblingStrikeSlowsTheMonsterAndNotTheCaster()
    {
        var magic = Load<MagicData>("Magic.json", m => m.Id);
        var items = Load<ItemData>("Items.json", i => i.Num);
        var row = magic[HobblingStrike];

        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType4Table.Returns(Load<MagicType4Data>("MagicType4.json", m => m.Id));
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 105, Ac = 1 });
        });

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        var monster = SpawnMonster(sessionManager);

        var execution = provider.GetRequiredService<IMagicExecutionService>();
        await execution.ExecuteAsync(caster, row, HobblingStrike, monster.UniqueId, new int[7], MagicCharge.Prepaid);

        output.WriteLine($"caster buffs after Hobbling Strike: {caster.ActiveBuffs.Count}, speed {caster.SpeedAmount}");

        caster.ActiveBuffs.Should().BeEmpty("a slow cast at a monster must not land on the caster");
        caster.SpeedAmount.Should().Be(100, "the caster's own speed must be untouched");
    }

    [Fact]
    public async Task AListOpeningScrollIsRefusedWithoutSpendingItsCooldownWhileThereIsNoPicker()
    {
        var clock = new ManualClock();
        var row = new MagicData
        {
            Id = DisguiseList, Type2 = (byte)MagicSkillType.Transform, Moral = (byte)SkillMoral.Self,
            UseItem = MagicCostService.DisguiseScrollItem, ItemGroup = MagicWeaponRequirement.NoWeaponNeeded,
        };
        var magic = new Dictionary<int, MagicData> { [DisguiseList] = row };
        var items = ItemsWith(Stackable(MagicCostService.DisguiseScrollItem));
        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 110, Ac = 1 });
        }, configureServices: services => services.AddSingleton<TimeProvider>(clock));

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        var sent = Record(caster);

        await CastThroughPipelineAsync(provider, clock, caster, row, MagicTargetingService.AreaTargetId, sent);

        var reply = sent.Should().ContainSingle().Subject;
        reply.GetOpcode().Should().Be((byte)GameOpcodes.GS_MAGIC_PROCESS);
        reply.ReadByte().Should().Be(
            (byte)MagicProcessOpcode.Fail,
            "the client has no mob picker, so the scroll must resolve its pending cast");
        reply.ReadInt().Should().Be(DisguiseList);
        caster.SkillCooldowns.Should().NotContainKey(DisguiseList);
    }

    [Fact]
    public async Task TransformingThatAlsoBuffsAnnouncesBothHalves()
    {
        var clock = new ManualClock();
        var (magic, transforms, buffs, items) = Shapeshift();
        var row = magic[ShapeshiftSkill];
        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType4Table.Returns(buffs);
            gameData.MagicType6Table.Returns(transforms);
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 110, Ac = 1 });
        }, configureServices: services => services.AddSingleton<TimeProvider>(clock));

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        caster.Nation = AccountNation.ElMorad;
        var sent = Record(caster);

        await CastThroughPipelineAsync(provider, clock, caster, row, caster.CharacterId, sent);

        foreach (var s in sent)
            output.WriteLine($"  0x{s.GetOpcode():X2} {Convert.ToHexString(s.GetBytes())}");

        var magicPackets = sent.Where(s => s.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS).ToList();
        magicPackets.Should().HaveCount(2, "a transformation that also buffs announces each of its two types");

        var state = sent.Should()
            .ContainSingle(s => s.GetOpcode() == (byte)GameOpcodes.GS_STATE_CHANGE).Subject;
        state.ReadInt().Should().Be(caster.CharacterId);
        state.ReadByte().Should().Be((byte)StateChangeType.Transformation);
        state.ReadInt().Should().Be(ShapeshiftSkill);
        state.RemainingBytes.Should().Be(0);

        var effecting = magicPackets[0];
        effecting.ReadByte().Should().Be((byte)MagicProcessOpcode.Effecting);
        effecting.ReadInt().Should().Be(ShapeshiftSkill);
        effecting.ReadInt().Should().Be(caster.CharacterId);
        effecting.ReadInt().Should().Be(caster.CharacterId);
        effecting.ReadInt().Should().Be(0);
        effecting.ReadInt().Should().Be(1, "data[1] flags the transformation as applied");
        effecting.ReadInt().Should().Be(0);
        effecting.ReadInt().Should().Be(ShapeshiftSeconds, "data[3] carries the duration");

        caster.TransformId.Should().Be(ShapeshiftModel);
    }

    [Fact]
    public async Task AMobPickedFromTheListTransformsWithOnlyTheDisguiseScroll()
    {
        var clock = new ManualClock();
        var row = new MagicData
        {
            Id = DisguiseSkill, Type1 = (byte)MagicSkillType.Transform, Moral = (byte)SkillMoral.Self,
            UseItem = TransformationGem, BeforeAction = MagicCostService.DisguiseScrollItem,
            ItemGroup = MagicWeaponRequirement.NoWeaponNeeded,
        };
        var magic = new Dictionary<int, MagicData> { [DisguiseSkill] = row };
        var transforms = new Dictionary<int, MagicType6Data>
        {
            [DisguiseSkill] = new()
            {
                Id = DisguiseSkill, TransformId = DisguiseModel, Duration = ShapeshiftSeconds,
                UserSkillUse = (byte)TransformationUse.Monster,
            },
        };
        var items = ItemsWith(Stackable(MagicCostService.DisguiseScrollItem), Stackable(TransformationGem));
        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType6Table.Returns(transforms);
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 110, Ac = 1 });
        }, configureServices: services => services.AddSingleton<TimeProvider>(clock));

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        for (var i = InventoryConstants.InventoryStart; i < caster.Inventory.Length; i++)
            caster.Inventory[i] = new ItemSlot();
        caster.Inventory[InventoryConstants.InventoryStart] = new ItemSlot
        {
            ItemId = MagicCostService.DisguiseScrollItem, Count = 10, Durability = 1
        };
        var sent = Record(caster);

        await CastThroughPipelineAsync(provider, clock, caster, row, caster.CharacterId, sent);

        caster.TransformId.Should().Be(
            DisguiseModel,
            "carrying the Disguise Scroll is enough on its own: it stands in for both the scroll and the gem");
        sent.Should().ContainSingle(s => s.GetOpcode() == (byte)GameOpcodes.GS_STATE_CHANGE);
        caster.Inventory[InventoryConstants.InventoryStart].Count.Should().Be(9, "the scroll that stood in for the gem is spent");
    }

    [Fact]
    public async Task LoggingBackInReTransformsACharacterWhoLoggedOutTransformed()
    {
        var (magic, transforms, _, items) = Shapeshift();

        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType6Table.Returns(transforms);
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 110, Ac = 1 });
        });

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, magic[ShapeshiftSkill], items);
        caster.ActiveBuffs[ShapeshiftSkill] = new ActiveBuff
        {
            MagicId = ShapeshiftSkill,
            CasterId = caster.CharacterId,
            Duration = ShapeshiftSeconds,
            ExpireTicks = DateTime.UtcNow.AddSeconds(3000).Ticks,
        };
        caster.RebuildSpecialStates(provider.GetRequiredService<IGameDataService>());
        var sent = Record(caster);

        await provider.GetRequiredService<ISavedMagicService>().RecastAsync(caster);

        caster.TransformId.Should().Be(ShapeshiftModel, "the saved buff still transforms the character");

        var state = sent.Should()
            .ContainSingle(s => s.GetOpcode() == (byte)GameOpcodes.GS_STATE_CHANGE).Subject;
        state.ReadInt().Should().Be(caster.CharacterId);
        state.ReadByte().Should().Be(
            (byte)StateChangeType.Transformation,
            "without this the client draws a normal character and cannot cancel it");
        state.ReadInt().Should().Be(ShapeshiftSkill);

        sent.Should().Contain(
            s => s.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS,
            "and the buff bar needs the effecting packet to show the icon");
    }

    [Fact]
    public void HighIntelligenceDoesNotInflateTheDisplayedResistances()
    {
        var gameData = Substitute.For<IGameDataService>();
        var inventory = new ItemSlot[InventoryConstants.InventoryTotal];
        for (var slot = 0; slot < inventory.Length; slot++)
            inventory[slot] = new ItemSlot();

        var stats = AbilityCalculator.Calculate(
            level: 70, strength: 60, stamina: 60, dexterity: 60, intelligence: 160,
            classId: 110, new CoefficientData { ClassId = 110, Ac = 1 }, inventory, gameData);

        output.WriteLine($"int 160 -> FireR={stats.FireR} ColdR={stats.ColdR} "
            + $"ResistanceBonus={stats.ResistanceBonus}");

        stats.ColdR.Should().Be(0, "the intelligence bonus is not a per-element resistance");
        stats.FireR.Should().Be(0);
        stats.MagicR.Should().Be(0);
        stats.ResistanceBonus.Should().Be(
            30, "an intelligence of 160 is worth half the excess, applied when damage is computed");
    }

    private static (Dictionary<int, MagicData> Magic, Dictionary<int, MagicType6Data> Transforms,
        Dictionary<int, MagicType4Data> Buffs, Dictionary<int, ItemData> Items) Shapeshift()
    {
        var magic = new Dictionary<int, MagicData>
        {
            [ShapeshiftSkill] = new()
            {
                Id = ShapeshiftSkill, Type1 = (byte)MagicSkillType.Transform, Type2 = (byte)MagicSkillType.Buff,
                Moral = (byte)SkillMoral.Self, UseItem = ShapeshiftCharm,
                ItemGroup = MagicWeaponRequirement.NoWeaponNeeded,
            },
        };
        var transforms = new Dictionary<int, MagicType6Data>
        {
            [ShapeshiftSkill] = new()
            {
                Id = ShapeshiftSkill, TransformId = ShapeshiftModel, Duration = ShapeshiftSeconds,
                UserSkillUse = (byte)TransformationUse.Special,
            },
        };
        var buffs = new Dictionary<int, MagicType4Data>
        {
            [ShapeshiftSkill] = new()
            {
                Id = ShapeshiftSkill, BuffType = (byte)BuffType.Speed, Duration = ShapeshiftSeconds,
                Speed = 120, AttackSpeed = 100, AcPct = 100, Attack = 100, MagicAttack = 100, MaxHPPct = 100,
                MaxMPPct = 100, HitRate = 100, AvoidRate = 100, ExpPct = 100,
            },
        };
        return (magic, transforms, buffs, ItemsWith(Stackable(ShapeshiftCharm)));
    }

    private static ItemData Stackable(int itemId) => new() { Num = itemId, Countable = 1, Duration = 1 };

    private static void GiveStones(UserSession caster, int stone, ushort count) =>
        caster.Inventory[InventoryConstants.InventoryStart + 1] = new ItemSlot { ItemId = stone, Count = count };

    private static List<Packet> Record(UserSession caster)
    {
        var sent = new List<Packet>();
        caster.Client.SendPacket(Arg.Do<Packet>(sent.Add), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        return sent;
    }

    private static NpcInstance SpawnMonster(SessionManager sessionManager) =>
        sessionManager.Regions.SpawnNpc(new NpcInstance
        {
            IsMonster = true,
            NpcId = 2000, NpcType = 0, ZoneId = 1, X = 50, Z = 50,
            MaxHp = 100000, Hp = 100000, Ac = 0, EvadeRate = 1
        });

    private static async Task CastThroughPipelineAsync(
        ServiceProvider provider, ManualClock clock, UserSession caster, MagicData row, int targetId,
        List<Packet>? sent = null)
    {
        var coordinator = provider.GetRequiredService<IMagicPacketCoordinator>();
        await coordinator.SendAsync(caster.Client, MagicProcessOpcode.Casting, row.Id, caster.CharacterId, targetId);
        sent?.Clear();
        clock.Advance(TimeSpan.FromMilliseconds(row.CastTime * MillisecondsPerTenth));
        await coordinator.SendAsync(caster.Client, MagicProcessOpcode.Effecting, row.Id, caster.CharacterId, targetId);
    }

    private static (Dictionary<int, MagicData> Magic, Dictionary<int, MagicType1Data> Strikes,
        Dictionary<int, MagicType4Data> Buffs) MasterSkills()
    {
        var magic = new Dictionary<int, MagicData>
        {
            [MasterBuff] = new()
            {
                Id = MasterBuff, Type1 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.Self,
                SkillLevel = MasterSkillLevel, UseItem = WardingScroll, ItemGroup = MagicWeaponRequirement.NoWeaponNeeded,
            },
            [MasterStrike] = new()
            {
                Id = MasterStrike, Type1 = (byte)MagicSkillType.Melee, Moral = (byte)SkillMoral.Enemy,
                SkillLevel = MasterSkillLevel, UseItem = VerdictScroll, ItemGroup = MagicWeaponRequirement.NoWeaponNeeded,
            },
        };
        var strikes = new Dictionary<int, MagicType1Data>
        {
            [MasterStrike] = new() { Id = MasterStrike, HitRate = 100, Hit = StrikeHit },
        };
        var buffs = new Dictionary<int, MagicType4Data>
        {
            [MasterBuff] = new()
            {
                Id = MasterBuff, BuffType = (byte)BuffType.Ac, Duration = 60, Ac = 30, AttackSpeed = 100, Speed = 100,
                AcPct = 100, Attack = 100, MagicAttack = 100, MaxHPPct = 100, MaxMPPct = 100, HitRate = 100,
                AvoidRate = 100, ExpPct = 100,
            },
        };
        return (magic, strikes, buffs);
    }

    private ServiceProvider CreateMasterSkillProvider(ManualClock clock)
    {
        var (magic, strikes, buffs) = MasterSkills();
        var items = Items.Value;
        return CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType1Table.Returns(strikes);
            gameData.MagicType4Table.Returns(buffs);
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 110, Ac = 1 });
        }, configureServices: services => services.AddSingleton<TimeProvider>(clock));
    }

    [Fact]
    public async Task AMasterSkillKeepsItsScrollAndSpendsOneClassStone()
    {
        var row = MasterSkills().Magic[MasterBuff];
        row.ConsumedItem.Should().Be(RogueToken);

        var clock = new ManualClock();
        using var provider = CreateMasterSkillProvider(clock);
        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, Items.Value);
        GiveStones(caster, RogueToken, 3);

        await CastThroughPipelineAsync(provider, clock, caster, row, caster.CharacterId);

        caster.ActiveBuffs.Should().ContainKey(MasterBuff);
        caster.Inventory[InventoryConstants.InventoryStart].ItemId.Should().Be(WardingScroll, "the scroll is the requirement, never the cost");
        caster.Inventory[InventoryConstants.InventoryStart + 1].Count.Should().Be(2);
    }

    [Fact]
    public async Task AMasterSkillIsRefusedWithoutItsStone()
    {
        var row = MasterSkills().Magic[MasterBuff];

        var clock = new ManualClock();
        using var provider = CreateMasterSkillProvider(clock);
        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, Items.Value);

        await CastThroughPipelineAsync(provider, clock, caster, row, caster.CharacterId);

        caster.ActiveBuffs.Should().NotContainKey(MasterBuff);
        caster.Inventory[InventoryConstants.InventoryStart].ItemId.Should().Be(WardingScroll);
    }

    [Fact]
    public async Task AMasterStrikeSpendsOneClassStone()
    {
        var row = MasterSkills().Magic[MasterStrike];
        row.ConsumedItem.Should().Be(PriestToken);

        var clock = new ManualClock();
        using var provider = CreateMasterSkillProvider(clock);
        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, Items.Value);
        GiveStones(caster, PriestToken, 2);
        var monster = SpawnMonster(sessionManager);

        await CastThroughPipelineAsync(provider, clock, caster, row, monster.UniqueId);

        monster.Hp.Should().BeLessThan(100000);
        caster.Inventory[InventoryConstants.InventoryStart].ItemId.Should().Be(VerdictScroll);
        caster.Inventory[InventoryConstants.InventoryStart + 1].Count.Should().Be(1);
    }

    private static UserSession CreateCaster(
        ServiceProvider provider, SessionManager sessionManager, MagicData row,
        Dictionary<int, ItemData> items)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        client.SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var caster = sessionManager.CreateSession(client, characterId: 505, accountId: 605);
        caster.Name = "Caster";
        caster.ZoneId = 1;
        caster.Nation = AccountNation.Karus;
        caster.Class = (short)(row.Id / 1000);
        caster.Level = 70;
        caster.Hp = 1000;
        caster.MaxHp = 1000;
        caster.Mp = 3000;
        caster.MaxMp = 3000;
        caster.Magic = 200;
        caster.X = 50;
        caster.Z = 50;
        caster.Stats.TotalHit = 300;
        caster.Stats.TotalHitrate = 100;
        caster.Stats.TotalEvasionrate = 1;
        for (var i = 0; i < caster.SkillPoints.Length; i++)
            caster.SkillPoints[i] = 99;
        sessionManager.Regions.AddToRegion(caster);

        if (row.UseItem != 0)
        {
            var proto = items[row.UseItem];
            caster.Inventory[InventoryConstants.InventoryStart] = new ItemSlot
            {
                ItemId = row.UseItem,
                Count = proto.Countable == 0 ? (ushort)1 : ArrowStack,
                Durability = proto.Countable == 0 ? proto.Duration : (short)0
            };
        }

        return caster;
    }

    [Fact]
    public async Task WeatheringRaisesColdResistanceThroughTheCastPipeline()
    {
        var magic = Load<MagicData>("Magic.json", m => m.Id);
        var items = Load<ItemData>("Items.json", i => i.Num);
        var row = magic[Weathering];

        var clock = new ManualClock();
        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType4Table.Returns(Load<MagicType4Data>("MagicType4.json", m => m.Id));
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 105, Ac = 1 });
        }, configureServices: services => services.AddSingleton<TimeProvider>(clock));

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        var before = caster.Stats.ColdR;

        await CastThroughPipelineAsync(provider, clock, caster, row, caster.CharacterId);

        output.WriteLine($"pipeline ColdR {before} -> {caster.Stats.ColdR}, buffs {caster.ActiveBuffs.Count}");
        caster.Stats.ColdR.Should().BeGreaterThan(before);
    }

    [Theory]
    [InlineData(RendingCut, "Rending Cut")]
    [InlineData(JointBreaker, "Joint Breaker")]
    [InlineData(RadiantBlow, "Radiant Blow")]
    public async Task StrikesDamageAMonsterThroughTheCastPipeline(int skillId, string name)
    {
        var magic = Load<MagicData>("Magic.json", m => m.Id);
        var items = Load<ItemData>("Items.json", i => i.Num);
        var row = magic[skillId];

        var clock = new ManualClock();
        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType1Table.Returns(Load<MagicType1Data>("MagicType1.json", m => m.Id));
            gameData.MagicType4Table.Returns(Load<MagicType4Data>("MagicType4.json", m => m.Id));
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 110, Ac = 1 });
        }, configureServices: services => services.AddSingleton<TimeProvider>(clock));

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        var monster = SpawnMonster(sessionManager);
        var before = monster.Hp;

        await CastThroughPipelineAsync(provider, clock, caster, row, monster.UniqueId);

        var damage = before - monster.Hp;
        output.WriteLine($"{name} through the pipeline: damage {damage}");
        damage.Should().BeGreaterThan(0, "{0} must damage a monster through the cast pipeline", name);
    }

    [Fact]
    public async Task AResistBuffIsRefusedWhileAnotherResistBuffIsRunning()
    {
        var magic = Load<MagicData>("Magic.json", m => m.Id);
        var items = Load<ItemData>("Items.json", i => i.Num);

        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType4Table.Returns(Load<MagicType4Data>("MagicType4.json", m => m.Id));
            gameData.GetCoefficient(Arg.Any<short>()).Returns(new CoefficientData { ClassId = 105, Ac = 1 });
        });

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, magic[Weathering], items);
        var execution = provider.GetRequiredService<IMagicExecutionService>();

        await execution.ExecuteAsync(caster, magic[Weathering], Weathering, caster.CharacterId, new int[7], MagicCharge.Prepaid);
        await execution.ExecuteAsync(caster, magic[WeatheringPlus], WeatheringPlus, caster.CharacterId, new int[7], MagicCharge.Prepaid);

        output.WriteLine($"after Weathering then Weathering+: ColdR={caster.Stats.ColdR} buffs={caster.ActiveBuffs.Count}");

        caster.Stats.ColdR.Should().Be(WeatheringResist, "one resistance buff at a time is the rule");
    }

    [Fact]
    public async Task FiringAnArrowTakesOneArrowNotTheWholeStack()
    {
        var magic = Load<MagicData>("Magic.json", m => m.Id);
        var items = Load<ItemData>("Items.json", i => i.Num);
        var row = magic[HobblingShot];

        using var provider = CreateProvider(_ => { }, gameData =>
        {
            gameData.GetMagic(Arg.Any<int>()).Returns(c => magic.GetValueOrDefault(c.Arg<int>()));
            gameData.GetItem(Arg.Any<int>()).Returns(c => items.GetValueOrDefault(c.Arg<int>()));
            gameData.MagicType2Table.Returns(Load<MagicType2Data>("MagicType2.json", m => m.Id));
        });

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var caster = CreateCaster(provider, sessionManager, row, items);
        caster.Inventory[InventoryConstants.InventoryStart] = new ItemSlot { ItemId = Arrow, Count = ArrowStack };

        var usage = provider.GetRequiredService<IMagicItemUsageService>();
        var consumed = await usage.TryConsumeArrowAsync(caster);

        var left = CountReagent(caster, Arrow);
        output.WriteLine($"arrows left after firing one: {left} (consumed={consumed})");

        consumed.Should().BeTrue();
        left.Should().Be(ArrowStack - 1, "firing one arrow must not destroy the rest of the stack");
    }

    private static int CountReagent(UserSession caster, int itemId)
    {
        var total = 0;
        for (var i = InventoryConstants.InventoryStart; i < caster.Inventory.Length; i++)
            if (caster.Inventory[i].ItemId == itemId)
                total += caster.Inventory[i].Count;
        return total;
    }
}
