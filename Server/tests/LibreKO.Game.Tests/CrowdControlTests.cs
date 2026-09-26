using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Common.Tests;
using LibreKO.Game.Catalog;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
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
    private const int Weaken = 105505;
    private const int Cripple = 105515;
    private const int Charge = 105535;
    private const int Guard = 101007;
    private const int GuardPlus = 105605;
    private const int BattleCry = 106781;
    private const int Cure = 491353;
    private const int Might = 105705;
    private const int Binding = 105630;
    private const byte ProvokeChange = 1;
    private const byte PlayerStrength = 60;
    private const short MightStrength = 10;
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
    private const short WeakenAmount = 15;
    private const short CrippleAmount = 20;
    private const short ChargeReach = 8;
    private const short GuardPct = 110;
    private const short GuardPlusPct = 120;
    private const short BattleCryAttack = 108;
    private const byte PartyRadius = 30;
    private const float DashStopShort = 1.5f;
    private const long AttackDelayTicks = 1000;
    private const short WholePercent = 100;
    private const int ImmunitySeconds = 6;
    private const short HalvingResist = 100;
    private const short MonsterAc = 400;
    private const int MonsterHp = 10_000;
    private const int RetailHitType = 1;
    private const byte RetailSecondaryCurse = 4;
    private const int EffectData = 7;
    private const int LayoutFixedBytes = 36;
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

        var retail = new[] { Slash, LegCutting, ShockStun, ExceedBreak, Scream, Weaken, Cripple, Charge, Guard, GuardPlus, BattleCry, Cure }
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
        buffs[Weaken].BuffType.Should().Be((byte)BuffType.Damage);
        buffs[Weaken].Attack.Should().Be((short)(WholePercent - WeakenAmount));
        buffs[Cripple].BuffType.Should().Be((byte)BuffType.AttackSpeed);
        buffs[Cripple].AttackSpeed.Should().Be((short)(WholePercent - CrippleAmount));
        magic[Charge].Range.Should().Be(ChargeReach, "a charge reaches as far as it rushes");
        ((SkillMoral)magic[BattleCry].Moral).Should().Be(SkillMoral.PartyAll);
        buffs[BattleCry].Radius.Should().Be(PartyRadius);
        magic[Slash].PrimaryType.Should().Be(MagicSkillType.Melee);
        magic[Slash].SecondaryType.Should().Be(MagicSkillType.None, "a strike carries no hidden retail rider");
        new[] { LegCutting, ShockStun, Scream, ExceedBreak, Weaken, Cripple }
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
    [InlineData("\"Strike\": { \"Hit\": -1 }")]
    [InlineData("\"Dash\": 0")]
    [InlineData("\"Dash\": 8, \"Buff\": { \"BuffType\": 2, \"Duration\": 5 }")]
    [InlineData("\"Finisher\": true")]
    [InlineData("\"Leap\": 6, \"Curse\": { \"Kind\": \"Stun\", \"Duration\": 2 }")]
    [InlineData("\"Stealth\": { \"Duration\": 0 }")]
    [InlineData("\"Curse\": { \"Kind\": \"Poison\", \"Duration\": 6, \"Amount\": 10 }")]
    [InlineData("\"Curse\": { \"Kind\": \"Blind\", \"Duration\": 4 }")]
    [InlineData("\"Curse\": { \"Kind\": \"Weaken\", \"Duration\": 5 }")]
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
    public async Task WeakenAndCrippleReachAMonster()
    {
        using var provider = Provider();
        var caster = Player(provider, 9511, out _);
        var monster = Monster(provider);
        var buffs = provider.GetRequiredService<CatalogContentFilter>().FilterBuffs(new Dictionary<int, MagicType4Data>());

        foreach (var curse in new[] { Weaken, Cripple })
            await CrowdControl(provider).TryCurseNpcAsync(caster, curse, monster.UniqueId, buffs[curse], new int[EffectData], MagicCharge.Prepaid);

        monster.Ailments.Weakened(MonsterHp).Should().Be(MonsterHp * (WholePercent - WeakenAmount) / WholePercent);
        monster.Ailments.Delayed(AttackDelayTicks).Should().Be(AttackDelayTicks * WholePercent / (WholePercent - CrippleAmount));
    }

    [Fact]
    public async Task ChargeRushesUpToItsReachAndStopsShortOfTheTarget()
    {
        using var provider = Provider();
        var crowdControl = CrowdControl(provider);
        var caster = Player(provider, 9512, out _);
        var nearX = caster.X + ChargeReach - 2;
        var farX = caster.X + ChargeReach + 10;

        crowdControl.CanDash(caster, Charge, farX, caster.Z).Should().BeFalse();
        crowdControl.CanDash(caster, Charge, nearX, caster.Z).Should().BeTrue();
        caster.CanTeleport = false;
        crowdControl.CanDash(caster, Charge, nearX, caster.Z).Should().BeFalse("a player barred from teleporting cannot rush");
        caster.CanTeleport = true;

        await crowdControl.DashAsync(caster, Charge, nearX, caster.Z);

        caster.X.Should().BeApproximately(nearX - DashStopShort, 0.2f);
    }

    [Fact]
    public void ABuffReplacesOnlyAWeakerOneOfItsKind()
    {
        using var provider = Provider();
        var rules = provider.GetRequiredService<IBuffRules>();
        var player = Player(provider, 9513, out _);
        var buffs = provider.GetRequiredService<CatalogContentFilter>().FilterBuffs(new Dictionary<int, MagicType4Data>());
        provider.GetRequiredService<IGameDataService>().MagicType4Table.Returns(buffs);

        Hold(player, Guard, BuffType.Ac, player.CharacterId);
        rules.Blocks(player, Guard, buffs[Guard]).Should().BeTrue("a running buff cannot be cast again");
        rules.Blocks(player, GuardPlus, buffs[GuardPlus]).Should().BeFalse("a stronger buff of the kind takes over");

        player.ActiveBuffs.Clear();
        Hold(player, GuardPlus, BuffType.Ac, player.CharacterId);
        rules.Blocks(player, Guard, buffs[Guard]).Should().BeTrue("a weaker buff never replaces a stronger one");

        player.ActiveBuffs.Clear();
        Hold(player, Weaken, BuffType.Damage, casterId: 1);
        rules.Blocks(player, BattleCry, buffs[BattleCry]).Should().BeTrue("a curse holds its slot until it is cured");
    }

    [Fact]
    public async Task CastingABuffObeysItsSlotAndTellsTheClientWhatItReplaced()
    {
        using var provider = Provider();
        var buffs = provider.GetRequiredService<CatalogContentFilter>().FilterBuffs(new Dictionary<int, MagicType4Data>());
        provider.GetRequiredService<IGameDataService>().MagicType4Table.Returns(buffs);
        var player = Player(provider, 9518, out var sent);
        player.Class = 101;

        await CastOnSelf(provider, player, Guard);
        await CastOnSelf(provider, player, GuardPlus);

        player.ActiveBuffs.Keys.Should().Equal(GuardPlus);
        sent.Should().Contain(packet => IsExpiryOf(packet, BuffType.Ac), "the replaced Guard leaves the buff bar");

        await CastOnSelf(provider, player, Guard);
        await CastOnSelf(provider, player, GuardPlus);

        player.ActiveBuffs.Keys.Should().Equal(GuardPlus);
        player.ActiveBuffs[GuardPlus].BonusAcPct.Should().Be(GuardPlusPct, "neither a weaker buff nor a recast gets through");
    }

    [Fact]
    public void AStrengthBuffCountsAsStrength()
    {
        using var provider = Provider();
        var gameData = provider.GetRequiredService<IGameDataService>();
        var player = Player(provider, 9519, out _);
        player.Class = 101;
        player.Strength = PlayerStrength;
        player.RecalculateStatsWithBuffs(gameData);
        var carryBefore = player.Stats.MaxWeight;

        Hold(player, Might, BuffType.Stats, player.CharacterId);
        player.ActiveBuffs[Might].BonusStr = MightStrength;
        player.RecalculateStatsWithBuffs(gameData);

        player.Stats.StrBonus.Should().Be(MightStrength);
        player.Stats.MaxWeight.Should().BeGreaterThan(carryBefore, "the buffed strength counts wherever strength does");
    }

    [Fact]
    public async Task BindingTurnsAMonsterAwayFromItsCurrentTarget()
    {
        using var provider = Provider();
        var gameData = provider.GetRequiredService<IGameDataService>();
        gameData.MagicType7Table.Returns(new Dictionary<int, MagicType7Data>
        {
            [Binding] = new() { Id = Binding, TargetChange = ProvokeChange },
        });
        var fighter = Player(provider, 9520, out _);
        var tank = Player(provider, 9521, out _);
        var monster = Monster(provider);
        provider.GetRequiredService<ICombatLifecycleService>().SetNpcAggro(monster, fighter);

        await provider.GetRequiredService<MagicAreaService>().ExecuteAsync(
            tank, new MagicData { Id = Binding, Type1 = (byte)MagicSkillType.Area }, Binding, monster.UniqueId,
            new int[EffectData], MagicCharge.Prepaid);

        monster.TargetUserId.Should().Be(tank.CharacterId);
    }

    [Fact]
    public void APartyBuffReachesTheNearbyParty()
    {
        using var provider = Provider();
        var rules = provider.GetRequiredService<IBuffRules>();
        var sessions = provider.GetRequiredService<SessionManager>();
        var leader = Player(provider, 9514, out _);
        var member = Player(provider, 9515, out _);
        Player(provider, 9516, out _);
        var party = sessions.Parties.CreateParty((short)leader.CharacterId);
        party.MemberIds[1] = (short)member.CharacterId;
        leader.PartyIndex = member.PartyIndex = party.Index;
        leader.IsPartyLeader = true;
        var cry = new MagicType4Data { Id = BattleCry, BuffType = (byte)BuffType.Damage, Attack = BattleCryAttack, Radius = PartyRadius };

        rules.Recipients(leader, leader, new MagicData { Id = BattleCry, Moral = (byte)SkillMoral.PartyAll }, cry)
            .Should().BeEquivalentTo([leader, member]);
        rules.Recipients(leader, leader, new MagicData { Id = Guard, Moral = (byte)SkillMoral.Self }, cry)
            .Should().Equal(leader);
    }

    [Fact]
    public async Task CureClearsEveryHarmfulEffectButKeepsAnAllysBuff()
    {
        using var provider = Provider();
        var buffs = provider.GetRequiredService<CatalogContentFilter>().FilterBuffs(new Dictionary<int, MagicType4Data>());
        var gameData = provider.GetRequiredService<IGameDataService>();
        gameData.MagicType4Table.Returns(buffs);
        gameData.MagicType5Table.Returns(new Dictionary<int, MagicType5Data>
        {
            [Cure] = new() { Id = Cure, Type = (byte)SpecialMagicType.RemoveBuff },
        });
        var player = Player(provider, 9517, out _);
        player.Class = 101;
        Hold(player, Weaken, BuffType.Damage, casterId: 1);
        Hold(player, BattleCry, BuffType.Damage, casterId: 1);
        player.ActiveOverTimeEffects[Scream] = new ActiveOverTimeEffect { MagicId = Scream, CasterId = 1, TickAmount = -10 };

        await provider.GetRequiredService<IMagicStatusEffectService>().ExecuteAsync(
            player, new MagicData { Id = Cure, Type1 = (byte)MagicSkillType.Special }, MagicSkillType.Special,
            Cure, player.CharacterId, new int[EffectData], MagicCharge.Prepaid);

        player.ActiveBuffs.Keys.Should().Equal(BattleCry);
        player.ActiveOverTimeEffects.Should().BeEmpty();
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
              { "Id": {{Weaken}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "CooldownGroup": "Support", "Curse": { "Kind": "Weaken", "Duration": {{SlowSeconds}}, "Amount": {{WeakenAmount}} } },
              { "Id": {{Cripple}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "CooldownGroup": "Support", "Curse": { "Kind": "Cripple", "Duration": {{SlowSeconds}}, "Amount": {{CrippleAmount}} } },
              { "Id": {{Charge}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1,
                "Dash": {{ChargeReach}}, "Curse": { "Kind": "Slow", "Duration": {{StunSeconds}}, "Amount": {{SlowAmount}} } },
              { "Id": {{Guard}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorDefence", "Requirement": 1,
                "Buff": { "BuffType": 2, "Duration": 20, "AcPct": {{GuardPct}} } },
              { "Id": {{GuardPlus}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorDefence", "Requirement": 1,
                "Buff": { "BuffType": 2, "Duration": 20, "AcPct": {{GuardPlusPct}} } },
              { "Id": {{BattleCry}}, "Class": "Warrior", "Page": "Mastery", "Requirement": 1,
                "Buff": { "BuffType": 4, "Duration": 60, "Attack": {{BattleCryAttack}}, "Party": true } },
              { "Id": {{Cure}}, "Class": "All", "Page": "Basic", "Requirement": 1, "Cleanse": true },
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

    private static Task CastOnSelf(ServiceProvider provider, UserSession player, int skillId) =>
        provider.GetRequiredService<IMagicStatusEffectService>().ExecuteAsync(
            player, new MagicData { Id = skillId, Type1 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.Self },
            MagicSkillType.Buff, skillId, player.CharacterId, new int[EffectData], MagicCharge.Prepaid);

    private static bool IsExpiryOf(Packet packet, BuffType buffType)
    {
        packet.ResetOffset();
        return packet.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS
            && packet.ReadByte() == (byte)MagicProcessOpcode.DurationExpired
            && packet.ReadByte() == (byte)buffType;
    }

    private static void Hold(UserSession player, int skillId, BuffType buffType, int casterId) =>
        player.ActiveBuffs[skillId] = new ActiveBuff
        {
            MagicId = skillId,
            CasterId = casterId,
            BuffType = buffType,
            ExpireTicks = DateTime.UtcNow.AddMinutes(1).Ticks,
        };

    private static MagicType4Data Row(BuffType buffType, short speed = 100) =>
        new() { BuffType = (byte)buffType, Speed = speed };

    private static ICrowdControlService CrowdControl(ServiceProvider provider) =>
        provider.GetRequiredService<ICrowdControlService>();

    private static MagicMeleeService Melee(ServiceProvider provider) =>
        provider.GetRequiredService<MagicMeleeService>();
}
