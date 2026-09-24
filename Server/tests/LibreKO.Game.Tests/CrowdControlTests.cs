using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Common.Tests;
using LibreKO.Game.Catalog;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class CrowdControlTests : EconomyTestBase, IDisposable
{
    private const int Sword = 120310000;
    private const int LegCutting = 105520;
    private const int ShockStun = 106820;
    private const int ExceedBreak = 106815;
    private const int Scream = 106802;
    private const int Execute = 105757;
    private const int MultipleShock = 105540;
    private const int Slash = 101003;
    private const int Hinder = 105605;

    private const short SlowAmount = 40;
    private const short SlowedSpeed = 60;
    private const short SlowSeconds = 6;
    private const short StunSeconds = 2;
    private const short BreakAmount = 25;
    private const short BrokenArmor = 75;
    private const short SilenceSeconds = 3;
    private const short SlashHit = 130;
    private const short SlashTrueDamage = 40;
    private const short ShockTrueDamage = 50;
    private const byte ShockHits = 3;
    private const byte ExecuteBelow = 30;
    private const short ExecuteTrueDamage = 200;
    private const int ImmunitySeconds = 6;
    private const short HalvingResist = 100;
    private const short MonsterAc = 400;
    private const int MonsterHp = 10_000;
    private const int RetailHitType = 1;
    private const byte RetailSecondaryCurse = 4;
    private const int EffectData = 7;
    private const int LayoutFixedBytes = 19;
    private const byte ForeignPage = 3;
    private const short KarusMage = 103;

    private readonly string _catalogRoot = Path.Combine(Path.GetTempPath(), "libreko-cc-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new();
    private readonly Dictionary<int, MagicType1Data> _strikes = [];

    public void Dispose()
    {
        if (Directory.Exists(_catalogRoot))
            Directory.Delete(_catalogRoot, recursive: true);
    }

    [Fact]
    public void ACatalogCurseBecomesADebuffOnTheEnemy()
    {
        using var provider = Provider();
        var filter = provider.GetRequiredService<CatalogContentFilter>();

        var retail = new[] { Slash, MultipleShock, Execute, LegCutting, ShockStun, ExceedBreak, Scream }
            .ToDictionary(id => id, id => new MagicData { Id = id, Type1 = (byte)MagicSkillType.Melee, Type2 = RetailSecondaryCurse });

        var magic = filter.FilterMagic(retail);
        var buffs = filter.FilterBuffs(new Dictionary<int, MagicType4Data>());

        magic[LegCutting].PrimaryType.Should().Be(MagicSkillType.Buff);
        magic[LegCutting].SecondaryType.Should().Be(MagicSkillType.None);
        ((SkillMoral)magic[LegCutting].Moral).Should().Be(SkillMoral.Enemy);
        buffs[LegCutting].BuffType.Should().Be((byte)BuffType.Speed);
        buffs[LegCutting].Speed.Should().Be(SlowedSpeed);
        buffs[ShockStun].BuffType.Should().Be((byte)BuffType.Stun);
        buffs[Scream].BuffType.Should().Be((byte)BuffType.SilenceTarget);
        buffs[ExceedBreak].BuffType.Should().Be((byte)BuffType.ReduceTarget);
        buffs[ExceedBreak].AcPct.Should().Be(BrokenArmor);
        magic[Slash].PrimaryType.Should().Be(MagicSkillType.Melee);
        magic[Slash].SecondaryType.Should().Be(MagicSkillType.None, "a strike carries no hidden retail rider");
        new[] { LegCutting, ShockStun, Scream, ExceedBreak }
            .Should().OnlyContain(id => !MagicBuffClassifier.IsBuff(buffs[id]), "every curse is a debuff");
    }

    [Fact]
    public void ACatalogStrikeSetsItsPowerAndTrueDamage()
    {
        using var provider = Provider();
        var filter = provider.GetRequiredService<CatalogContentFilter>();

        var strikes = filter.FilterStrikes(new Dictionary<int, MagicType1Data>
        {
            [Slash] = new() { Id = Slash, Hit = 120, HitType = RetailHitType },
            [MultipleShock] = new() { Id = MultipleShock },
            [Execute] = new() { Id = Execute },
        });

        strikes[Slash].Hit.Should().Be(SlashHit);
        strikes[Slash].AddDamage.Should().Be(SlashTrueDamage);
        strikes[Slash].HitType.Should().Be(0, "a catalog strike rolls against the target's evasion");
        var missing = () => filter.FilterStrikes(new Dictionary<int, MagicType1Data>());
        missing.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("\"Buff\": { \"BuffType\": 2, \"Duration\": 5 }, \"Curse\": { \"Kind\": \"Stun\", \"Duration\": 2 }")]
    [InlineData("\"Curse\": { \"Kind\": \"Slow\", \"Duration\": 5, \"Amount\": 100 }")]
    [InlineData("\"Curse\": { \"Kind\": \"Stun\", \"Duration\": 0 }")]
    [InlineData("\"Strike\": { \"Hit\": 100, \"Hits\": 0 }")]
    [InlineData("\"Strike\": { \"Hit\": 100, \"BelowHpPct\": 100 }")]
    public void AnImpossibleSkillEffectIsRefused(string effect)
    {
        WriteItems();
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile),
            $"[{{ \"Id\": {LegCutting}, \"Class\": \"Warrior\", \"Page\": \"Style\", \"Style\": \"WarriorAttack\", \"Requirement\": 1, {effect} }}]");

        var load = () => ContentCatalog.Load(_catalogRoot);

        load.Should().Throw<InvalidOperationException>().WithMessage($"*{LegCutting}*");
    }

    [Theory]
    [InlineData(0, SlowSeconds)]
    [InlineData(HalvingResist, SlowSeconds / 2)]
    [InlineData(10_000, 1)]
    public void ResistanceShortensACurse(short coldResist, short expected)
    {
        using var provider = Provider();
        var target = Player(provider, 9501, out _);
        target.Stats.ColdR = coldResist;

        CrowdControl(provider).DurationAgainst(LegCutting, SlowSeconds, target).Should().Be(expected);
    }

    [Fact]
    public void AResistanceDoesNotShortenARetailCurse()
    {
        using var provider = Provider();
        var target = Player(provider, 9502, out _);
        target.Stats.ColdR = HalvingResist;

        CrowdControl(provider).DurationAgainst(Hinder, SlowSeconds, target).Should().Be(SlowSeconds);
    }

    [Fact]
    public void AStunnedPlayerIsImmuneToAnotherStunUntilTheGraceEnds()
    {
        using var provider = Provider();
        var crowdControl = CrowdControl(provider);
        var caster = Player(provider, 9503, out _);
        var target = Player(provider, 9504, out _);
        var stun = Row(BuffType.Stun);

        crowdControl.IsImmune(caster, target, stun).Should().BeFalse();
        crowdControl.GrantImmunity(caster, target, stun, StunSeconds);

        crowdControl.IsImmune(caster, target, stun).Should().BeTrue();
        crowdControl.IsImmune(caster, target, Row(BuffType.SilenceTarget)).Should().BeFalse("each kind of control has its own grace");
        _clock.Advance(TimeSpan.FromSeconds(StunSeconds + ImmunitySeconds - 1));
        crowdControl.IsImmune(caster, target, stun).Should().BeTrue();
        _clock.Advance(TimeSpan.FromSeconds(1));
        crowdControl.IsImmune(caster, target, stun).Should().BeFalse();
    }

    [Fact]
    public void ASlowAndAFreezeShareOneGrace()
    {
        using var provider = Provider();
        var crowdControl = CrowdControl(provider);
        var caster = Player(provider, 9505, out _);
        var target = Player(provider, 9506, out _);

        crowdControl.GrantImmunity(caster, target, Row(BuffType.Speed, speed: SlowedSpeed), SlowSeconds);

        crowdControl.IsImmune(caster, target, Row(BuffType.Freeze)).Should().BeTrue();
        crowdControl.IsImmune(caster, target, Row(BuffType.Speed, speed: 150)).Should().BeFalse("a haste is not a control");
    }

    [Fact]
    public void ControllingYourselfGrantsNoGrace()
    {
        using var provider = Provider();
        var crowdControl = CrowdControl(provider);
        var player = Player(provider, 9507, out _);

        crowdControl.GrantImmunity(player, player, Row(BuffType.Stun), StunSeconds);

        player.CrowdControlImmuneUntil.Should().BeEmpty();
    }

    [Fact]
    public void AStunBuffStopsThePlayer()
    {
        using var provider = Provider();
        var player = Player(provider, 9508, out _);
        player.Class = 101;

        player.ActiveBuffs[ShockStun] = new ActiveBuff
        {
            MagicId = ShockStun,
            BuffType = BuffType.Stun,
            BonusSpeed = 0,
            Duration = StunSeconds,
            ExpireTicks = DateTime.UtcNow.AddMinutes(1).Ticks,
        };
        player.RecalculateStatsWithBuffs(provider.GetRequiredService<IGameDataService>());

        player.IsStunned.Should().BeTrue();
        player.CanUseSkills.Should().BeFalse();
        player.SpeedAmount.Should().Be(1);
    }

    [Fact]
    public async Task ACurseOnAMonsterStunsSlowsAndBreaksItsArmour()
    {
        using var provider = Provider();
        var crowdControl = CrowdControl(provider);
        var caster = Player(provider, 9509, out _);
        var monster = Monster(provider);
        var buffs = provider.GetRequiredService<CatalogContentFilter>().FilterBuffs(new Dictionary<int, MagicType4Data>());

        foreach (var curse in new[] { ShockStun, LegCutting, ExceedBreak, Scream })
        {
            (await crowdControl.TryCurseNpcAsync(caster, curse, monster.UniqueId, buffs[curse], new int[EffectData], MagicCharge.Prepaid))
                .Should().BeTrue();
        }

        var now = _clock.GetUtcNow().UtcTicks;
        monster.Ailments.IsStunned(now).Should().BeTrue();
        monster.Ailments.IsSilenced(now).Should().BeTrue();
        monster.Ailments.SpeedPercent.Should().Be(SlowedSpeed);
        monster.EffectiveAc.Should().Be((short)(MonsterAc * BrokenArmor / 100));
        monster.TargetUserId.Should().Be(caster.CharacterId, "a curse draws the monster's anger");

        _clock.Advance(TimeSpan.FromMinutes(1));
        monster.Ailments.Expire(_clock.GetUtcNow().UtcTicks);
        monster.Ailments.IsStunned(_clock.GetUtcNow().UtcTicks).Should().BeFalse();
        monster.Ailments.SpeedPercent.Should().Be(NpcAilments.NeutralPercent);
        monster.EffectiveAc.Should().Be(MonsterAc);
    }

    [Fact]
    public async Task ARetailBuffOnAMonsterIsLeftToTheRetailPath()
    {
        using var provider = Provider();
        var caster = Player(provider, 9510, out _);
        var monster = Monster(provider);

        (await CrowdControl(provider).TryCurseNpcAsync(
                caster, Hinder, monster.UniqueId, Row(BuffType.Ac), new int[EffectData], MagicCharge.Prepaid))
            .Should().BeFalse();
    }

    [Fact]
    public async Task AMultiHitStrikeLandsEveryBlow()
    {
        using var provider = Provider();
        var caster = Player(provider, 9511, out _);
        var monster = Monster(provider);
        _strikes[MultipleShock] = new MagicType1Data { Id = MultipleShock, AddDamage = ShockTrueDamage };

        await Melee(provider).ExecuteAsync(
            caster, new MagicData { Id = MultipleShock }, MultipleShock, monster.UniqueId, new int[EffectData], MagicCharge.Prepaid);

        monster.Hp.Should().Be(MonsterHp - ShockTrueDamage * ShockHits);
    }

    [Fact]
    public async Task ExecuteIsRefusedWithAReplyUntilTheTargetIsWeak()
    {
        using var provider = Provider();
        var caster = Player(provider, 9512, out var sent);
        var monster = Monster(provider);
        _strikes[Execute] = new MagicType1Data { Id = Execute, AddDamage = ExecuteTrueDamage };
        var melee = Melee(provider);

        await melee.ExecuteAsync(caster, new MagicData { Id = Execute }, Execute, monster.UniqueId, new int[EffectData], MagicCharge.Prepaid);

        monster.Hp.Should().Be(MonsterHp);
        Last(sent, GameOpcodes.GS_MAGIC_PROCESS).Should().NotBeNull("a refused skill still answers");

        monster.Hp = MonsterHp * (ExecuteBelow - 1) / 100;
        await melee.ExecuteAsync(caster, new MagicData { Id = Execute }, Execute, monster.UniqueId, new int[EffectData], MagicCharge.Prepaid);

        monster.Hp.Should().Be(MonsterHp * (ExecuteBelow - 1) / 100 - ExecuteTrueDamage);
    }

    [Fact]
    public void EveryPlayerLearnsAnotherClasssCurseValues()
    {
        using var provider = Provider();
        var mage = Player(provider, 9513, out _);
        mage.Class = KarusMage;

        var layout = provider.GetRequiredService<IPlayStyleService>().BuildLoginPackets(mage)[0];
        layout.ResetOffset();
        layout.ReadByte();
        var pages = new Dictionary<int, byte>();
        var count = layout.ReadShort();
        for (var index = 0; index < count; index++)
        {
            var id = layout.ReadInt();
            pages[id] = layout.ReadByte();
            layout.ReadBytes(LayoutFixedBytes - sizeof(byte));
            layout.ReadString();
            layout.ReadString();
        }

        pages.Should().ContainKey(LegCutting).WhoseValue.Should().Be(ForeignPage);
        pages.Should().NotContainKey(Slash, "a strike of another class needs no values");
    }

    private ServiceProvider Provider()
    {
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.GetCoefficient(Arg.Any<short>()).Returns(call => CreateBasicCoefficient(call.Arg<short>()));
                gameData.MagicType1Table.Returns(_strikes);
                gameData.GetMagic(Arg.Any<int>()).Returns(call => new MagicData { Id = call.Arg<int>() });
            },
            settings =>
            {
                settings.PlayStyles.Enabled = true;
                settings.PlayStyles.CrowdControlImmunitySeconds = ImmunitySeconds;
                settings.PlayStyles.ResistHalvingPoint = HalvingResist;
                settings.Catalog.Enabled = true;
                settings.Catalog.Directory = _catalogRoot;
            },
            services => services.AddSingleton<TimeProvider>(_clock));

        WriteItems();
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile), $$"""
            [
              { "Id": {{Slash}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "Strike": { "Hit": {{SlashHit}}, "TrueDamage": {{SlashTrueDamage}} } },
              { "Id": {{MultipleShock}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "Strike": { "Hit": 0, "TrueDamage": {{ShockTrueDamage}}, "Hits": {{ShockHits}} } },
              { "Id": {{Execute}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "Strike": { "Hit": 0, "TrueDamage": {{ExecuteTrueDamage}}, "BelowHpPct": {{ExecuteBelow}} } },
              { "Id": {{LegCutting}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "Curse": { "Kind": "Slow", "Duration": {{SlowSeconds}}, "Amount": {{SlowAmount}}, "Resist": "Cold" } },
              { "Id": {{ShockStun}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "Curse": { "Kind": "Stun", "Duration": {{StunSeconds}}, "Resist": "Lightning" } },
              { "Id": {{ExceedBreak}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "Curse": { "Kind": "ArmorBreak", "Duration": {{SlowSeconds}}, "Amount": {{BreakAmount}} } },
              { "Id": {{Scream}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "Curse": { "Kind": "Silence", "Duration": {{SilenceSeconds}}, "Resist": "Magic" } }
            ]
            """);
        provider.GetRequiredService<CatalogContentFilter>().FilterItems(new Dictionary<int, ItemData>());
        return provider;
    }

    private void WriteItems()
    {
        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Weapons.json"), $"[{{ \"Id\": {Sword}, \"Style\": \"WarriorAttack\", \"Tier\": 1 }}]");
    }

    private static NpcInstance Monster(ServiceProvider provider)
    {
        var monster = Npc(provider, npcType: 0);
        monster.IsMonster = true;
        monster.Ac = MonsterAc;
        monster.MaxHp = MonsterHp;
        monster.Hp = MonsterHp;
        monster.EvadeRate = 1;
        return monster;
    }

    private static MagicType4Data Row(BuffType buffType, short speed = 100) =>
        new() { BuffType = (byte)buffType, Speed = speed };

    private static ICrowdControlService CrowdControl(ServiceProvider provider) =>
        provider.GetRequiredService<ICrowdControlService>();

    private static MagicMeleeService Melee(ServiceProvider provider) =>
        provider.GetRequiredService<MagicMeleeService>();
}
