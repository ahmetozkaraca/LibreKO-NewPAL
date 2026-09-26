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

public sealed class RogueKitTests : EconomyTestBase, IDisposable
{
    private const int Dagger = 110110000;
    private const int Bow = 160210000;
    private const int Shield = 410110000;
    private const int Arrow = 391010000;

    private const int Stab = 102005;
    private const int Spike = 107655;
    private const int CripplingArrow = 107505;
    private const int PoisonArrow = 107510;
    private const int HuntersMark = 107535;
    private const int PinningShot = 107550;
    private const int BlindingStrafe = 108580;
    private const int ShadowStep = 107630;
    private const int Tumble = 107730;
    private const int Evade = 107710;
    private const int EvadePlus = 107760;
    private const int Parry = 108710;
    private const int BloodDrain = 107610;
    private const int KillingIntent = 108820;
    private const int Hide = 107700;
    private const int PartyStealth = 108700;
    private const int Vanish = 107645;
    private const int RetailSlow = 105605;

    private const short KarusRogue = 102;
    private const byte OneHanded = 1;
    private const byte TwoHandedLeft = 4;
    private const byte RogueLevel = 80;

    private const short StabHit = 60;
    private const short SpikeHit = 140;
    private const short SpikeTrueDamage = 100;
    private const short ArrowHit = 40;
    private const short PoisonHit = 30;
    private const short PoisonSeconds = 6;
    private const short PoisonPercent = 10;
    private const short MarkSeconds = 8;
    private const byte MarkPercent = 10;
    private const short RootSeconds = 2;
    private const short BlindSeconds = 4;
    private const byte BlindPercent = 30;
    private const short SlowSeconds = 5;
    private const short SlowAmount = 30;
    private const short StepReach = 8;
    private const short LeapReach = 6;
    private const short EvadeRate = 125;
    private const short EvadePlusRate = 140;
    private const short LifestealPercent = 10;
    private const short HideSeconds = 60;
    private const short PartyStealthSeconds = 5;
    private const short VanishSeconds = 4;
    private const byte RetailCastTime = 16;
    private const short BuffSeconds = 15;
    private const byte LifestealBuff = 35;
    private const byte IntentBuff = 36;
    private const byte ParryBuff = 157;
    private const byte EvadeBuff = 9;

    private const short OpeningHit = 20;
    private const int MaxConditions = 3;
    private const int BehindArc = 120;
    private const int AmbushSeconds = 2;
    private const int RiposteSeconds = 3;
    private const int TumbleSeconds = 1;
    private const short WholePercent = 100;
    private const short NoSpeed = 0;
    private const int ImmunitySeconds = 6;
    private const float Step = 2f;
    private const float Facing = 0f;
    private const float FacingAway = 314f;
    private const int EffectData = 7;
    private const int MonsterAc = 400;
    private const int MonsterHp = 100_000;
    private const int PlayerHp = 10_000;
    private const int Blow = 1_000;
    private const int Drained = 100;
    private const int WoundedHp = 5_000;
    private const byte Certain = 100;
    private const float LeapTolerance = 0.3f;

    private static readonly int[] AllSkills =
    [
        Stab, Spike, CripplingArrow, PoisonArrow, HuntersMark, PinningShot, BlindingStrafe, ShadowStep, Tumble,
        Evade, EvadePlus, Parry, BloodDrain, KillingIntent, Hide, PartyStealth, Vanish,
    ];

    private readonly string _catalogRoot = Path.Combine(Path.GetTempPath(), "libreko-rogue-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new();

    public void Dispose()
    {
        if (Directory.Exists(_catalogRoot))
            Directory.Delete(_catalogRoot, recursive: true);
    }

    [Fact]
    public void AnArrowShootsFirstAndCursesOnTheHit()
    {
        using var provider = Provider();
        var filter = provider.GetRequiredService<CatalogContentFilter>();

        var magic = filter.FilterMagic(AllSkills.ToDictionary(
            id => id,
            id => new MagicData
            {
                Id = id,
                Type1 = (byte)(id == Stab ? MagicSkillType.Melee : MagicSkillType.Ranged),
                Type2 = (byte)MagicSkillType.OverTime,
                UseItem = id == Stab ? 0 : Arrow,
                ItemGroup = OneHanded,
            }));
        var volleys = filter.FilterVolleys(new[] { CripplingArrow, PoisonArrow, HuntersMark, PinningShot, BlindingStrafe }.ToDictionary(
            id => id,
            id => new MagicType2Data { Id = id, HitType = 2, HitRate = 80, AddDamage = 400, NeedArrow = 5 }));
        var overTime = filter.FilterOverTime(new Dictionary<int, MagicType3Data>());

        magic[CripplingArrow].PrimaryType.Should().Be(MagicSkillType.Ranged);
        magic[CripplingArrow].SecondaryType.Should().Be(MagicSkillType.Buff, "the slow rides on the arrow");
        magic[PoisonArrow].SecondaryType.Should().Be(MagicSkillType.OverTime, "poison ticks over time");
        magic[CripplingArrow].UseItem.Should().Be(0, "a catalog arrow needs no arrow item");
        magic[Stab].SecondaryType.Should().Be(MagicSkillType.None);
        magic[Stab].ItemGroup.Should().Be(MagicWeaponRequirement.NoWeaponNeeded, "the stance decides the weapon, not the retail group");
        volleys[CripplingArrow].AddDamage.Should().Be(ArrowHit);
        volleys[CripplingArrow].HitType.Should().Be(0);
        volleys[CripplingArrow].HitRate.Should().Be(WholePercent);
        volleys[CripplingArrow].NeedArrow.Should().Be(1);
        overTime[PoisonArrow].Duration.Should().Be((byte)PoisonSeconds);
        overTime[PoisonArrow].Attribute.Should().Be((byte)MagicAttribute.Poison);
        overTime[PoisonArrow].TimeDamage.Should().BeNegative();
    }

    [Fact]
    public void TheNewCursesBecomeDebuffsOfTheirOwnKind()
    {
        using var provider = Provider();
        var buffs = Buffs(provider);

        buffs[HuntersMark].BuffType.Should().Be((byte)BuffType.ProhibitInvis);
        buffs[HuntersMark].SpecialAmount.Should().Be(MarkPercent);
        buffs[BlindingStrafe].BuffType.Should().Be((byte)BuffType.Blind);
        buffs[BlindingStrafe].SpecialAmount.Should().Be(BlindPercent);
        buffs[PinningShot].BuffType.Should().Be((byte)BuffType.Freeze);
        buffs[PinningShot].Speed.Should().Be(NoSpeed);
        buffs.Should().NotContainKey(PoisonArrow, "poison is a damage over time, not a buff slot");
        new[] { HuntersMark, BlindingStrafe, PinningShot, CripplingArrow }
            .Should().OnlyContain(id => !MagicBuffClassifier.IsBuff(buffs[id]));
    }

    [Fact]
    public void RogueBuffsCarryEvasionLifestealAndTheirOwnSlots()
    {
        using var provider = Provider();
        var buffs = Buffs(provider);

        buffs[Evade].BuffType.Should().Be(EvadeBuff);
        buffs[Evade].AvoidRate.Should().Be(EvadeRate);
        buffs[BloodDrain].BuffType.Should().Be(LifestealBuff);
        buffs[BloodDrain].SpecialAmount.Should().Be(LifestealPercent);
        buffs[KillingIntent].BuffType.Should().Be(IntentBuff);
        buffs[Parry].BuffType.Should().Be(ParryBuff);
        new[] { Evade, BloodDrain, KillingIntent, Parry }.Should().OnlyContain(id => MagicBuffClassifier.IsBuff(buffs[id]));
    }

    [Fact]
    public void MovesAndEscapesGoOffAtOnce()
    {
        using var provider = Provider();
        var filter = provider.GetRequiredService<CatalogContentFilter>();

        var magic = filter.FilterMagic(AllSkills.ToDictionary(
            id => id,
            id => new MagicData { Id = id, Type1 = (byte)MagicSkillType.Stealth, CastTime = RetailCastTime, Moral = (byte)SkillMoral.Enemy }));
        var stealth = filter.FilterStealth(new[] { Hide, PartyStealth, Vanish }.ToDictionary(
            id => id,
            id => new MagicType9Data { Id = id, StateChange = (byte)MagicStealthType.DispelOnMove, Duration = 40 }));

        magic[ShadowStep].PrimaryType.Should().Be(MagicSkillType.Buff);
        ((SkillMoral)magic[ShadowStep].Moral).Should().Be(SkillMoral.Enemy);
        magic[ShadowStep].Range.Should().Be(StepReach);
        magic[ShadowStep].CastTime.Should().Be(0);
        ((SkillMoral)magic[Tumble].Moral).Should().Be(SkillMoral.Self);
        magic[Tumble].CastTime.Should().Be(0);
        magic[Vanish].PrimaryType.Should().Be(MagicSkillType.Stealth);
        magic[Vanish].CastTime.Should().Be(0);
        magic[Hide].CastTime.Should().Be(RetailCastTime, "only the escapes skip the cast");
        ((SkillMoral)magic[BloodDrain].Moral).Should().Be(SkillMoral.Self, "a personal buff lands on its caster");
        stealth[Hide].StateChange.Should().Be((byte)MagicStealthType.DispelOnAttack, "a rogue can move while hidden");
        stealth[Hide].Duration.Should().Be(HideSeconds);
        stealth[Vanish].Duration.Should().Be(VanishSeconds);
    }

    [Fact]
    public void AResetMustNameAChainOfTheCatalog()
    {
        WriteItems();
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile),
            $"[{{ \"Id\": {Evade}, \"Class\": \"Rogue\", \"Page\": \"Style\", \"Style\": \"RogueUtility\", \"Requirement\": 1, \"Buff\": {{ \"BuffType\": 9, \"Duration\": 8, \"Resets\": \"Nowhere\" }} }}]");

        var load = () => ContentCatalog.Load(_catalogRoot);

        load.Should().Throw<InvalidOperationException>().WithMessage($"*{Evade}*");
    }

    [Fact]
    public void EachSkillWaitsForItsStance()
    {
        using var provider = Provider();
        var styles = provider.GetRequiredService<IPlayStyleService>();
        var rogue = Rogue(provider, 9601, out _);

        Equip(provider, rogue, right: Bow, left: Dagger);
        styles.IsLearned(rogue, Magic(CripplingArrow)).Should().BeTrue();
        styles.IsLearned(rogue, Magic(Stab)).Should().BeFalse("the dagger idles under a drawn bow");
        styles.IsLearned(rogue, Magic(Evade)).Should().BeTrue("a utility skill works in any stance");

        Equip(provider, rogue, right: Dagger, left: Dagger);
        styles.IsLearned(rogue, Magic(Stab)).Should().BeTrue();
        styles.IsLearned(rogue, Magic(CripplingArrow)).Should().BeFalse();
        styles.IsLearned(rogue, Magic(Parry)).Should().BeFalse("the shield is lowered");

        Equip(provider, rogue, right: Bow, left: Dagger, shieldRaised: true);
        styles.IsLearned(rogue, Magic(Parry)).Should().BeTrue();
        styles.IsLearned(rogue, Magic(Stab)).Should().BeTrue("the off-hand dagger fights beside the shield");
        styles.IsLearned(rogue, Magic(CripplingArrow)).Should().BeFalse();
    }

    [Fact]
    public void TheStyleStateTellsTheClientTheStance()
    {
        using var provider = Provider();
        var rogue = Rogue(provider, 9602, out _);
        Equip(provider, rogue, right: Dagger, left: Dagger, shieldRaised: true);

        var state = provider.GetRequiredService<IPlayStyleService>().BuildLoginPackets(rogue)[1];
        state.ResetOffset();

        state.ReadByte().Should().Be((byte)PlayStyleSubOpcode.State);
        state.ReadByte().Should().Be((byte)WeaponStyle.RogueAssassin);
        state.ReadByte();
        ((CombatStance)state.ReadByte()).Should().Be(CombatStance.Dagger | CombatStance.Shield);
    }

    [Fact]
    public void OnlyAFinisherCountsOpenings()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9603, out _);
        var target = Rogue(provider, 9604, out _);
        FaceAwayFrom(target, rogue);

        tactics.ClaimOpening(rogue, Stab, target).Should().Be(OpeningResult.None);
        tactics.ClaimOpening(rogue, Spike, target).Conditions.Should().Be(1);
        FaceToward(target, rogue);
        tactics.ClaimOpening(rogue, Spike, target).Should().Be(OpeningResult.None, "a target that faces you gives nothing");
    }

    [Fact]
    public void AControlledTargetOpensUpAndKillingIntentSeesOpeningsEverywhere()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9605, out _);
        var target = Rogue(provider, 9606, out _);
        FaceToward(target, rogue);

        Hold(target, CripplingArrow, BuffType.Speed, rogue.CharacterId, speed: WholePercent - SlowAmount);
        tactics.ClaimOpening(rogue, Spike, target).Conditions.Should().Be(1);

        target.ActiveBuffs.Clear();
        Hold(target, RetailSlow, BuffType.Speed, target.CharacterId, speed: WholePercent - SlowAmount);
        tactics.ClaimOpening(rogue, Spike, target).Conditions.Should().Be(0, "a slow cast on oneself is no opening");

        Hold(rogue, KillingIntent, (BuffType)IntentBuff, rogue.CharacterId);
        tactics.ClaimOpening(rogue, Spike, target).Should().Be(new OpeningResult(OpeningHit, 1));
    }

    [Fact]
    public void AmbushAndRiposteAreSpentByOneFinisherAndThreeOpeningsIsTheMost()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9607, out _);
        var target = Rogue(provider, 9608, out _);
        FaceAwayFrom(target, rogue);
        Hold(target, CripplingArrow, BuffType.Speed, rogue.CharacterId, speed: WholePercent - SlowAmount);
        rogue.Invisibility = InvisibilityType.DispelOnAttack;
        tactics.LeaveStealth(rogue);
        rogue.Openings.RiposteUntilTicks = _clock.GetUtcNow().UtcTicks + TimeSpan.FromSeconds(RiposteSeconds).Ticks;

        tactics.ClaimOpening(rogue, Spike, target).Should().Be(new OpeningResult(OpeningHit * MaxConditions, MaxConditions));
        tactics.ClaimOpening(rogue, Spike, target).Conditions.Should().Be(2, "the ambush and the riposte were spent");
    }

    [Fact]
    public void AnAmbushFadesAfterItsWindow()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9609, out _);
        var target = Rogue(provider, 9610, out _);
        FaceToward(target, rogue);
        rogue.Invisibility = InvisibilityType.DispelOnAttack;
        tactics.LeaveStealth(rogue);

        _clock.Advance(TimeSpan.FromSeconds(AmbushSeconds + 1));

        tactics.ClaimOpening(rogue, Spike, target).Should().Be(OpeningResult.None);
    }

    [Fact]
    public void AMonsterShowsItsBackWhileItFightsSomeoneElseOrHasNotNoticedYou()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9611, out _);
        var tank = Rogue(provider, 9612, out _);
        var monster = Monster(provider);
        rogue.Z = monster.Z - Step;
        tank.Z = monster.Z + Step;

        tactics.ClaimOpening(rogue, Spike, monster).Conditions.Should().Be(1, "an unaware monster is taken from behind");

        monster.TargetUserId = tank.CharacterId;
        tactics.ClaimOpening(rogue, Spike, monster).Conditions.Should().Be(1, "the monster faces the tank");

        monster.TargetUserId = rogue.CharacterId;
        tactics.ClaimOpening(rogue, Spike, monster).Conditions.Should().Be(0, "a monster faces the one it fights");
    }

    [Fact]
    public async Task ATumbleDodgesEverythingInItsWindowAndGrantsARiposte()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9613, out var sent);
        rogue.Openings.TumbleUntilTicks = _clock.GetUtcNow().UtcTicks + TimeSpan.FromSeconds(TumbleSeconds).Ticks;

        (await tactics.TryAvoidAsync(rogue)).Should().BeTrue();
        (await tactics.TryAvoidAsync(rogue)).Should().BeTrue("the roll dodges every attack while it lasts");
        rogue.Openings.RiposteUntilTicks.Should().BeGreaterThan(_clock.GetUtcNow().UtcTicks);
        sent.Should().Contain(packet => IsPlayStyle(packet, PlayStyleSubOpcode.Riposte));

        _clock.Advance(TimeSpan.FromSeconds(TumbleSeconds + 1));
        (await tactics.TryAvoidAsync(rogue)).Should().BeFalse();
    }

    [Fact]
    public async Task AParryBlocksOneAttackAndReadiesTheQuickStrike()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var timing = provider.GetRequiredService<IMagicTimingService>();
        var rogue = Rogue(provider, 9614, out var sent);
        Hold(rogue, Parry, BuffType.BlockPhysicalDamage, rogue.CharacterId);
        timing.OnCastAccepted(rogue, new MagicData { Id = Stab, ReCastTime = BuffSeconds });

        (await tactics.TryAvoidAsync(rogue)).Should().BeTrue();

        rogue.ActiveBuffs.Should().NotContainKey(Parry, "a parry is spent on the attack it stops");
        (await tactics.TryAvoidAsync(rogue)).Should().BeFalse();
        timing.CheckCasting(rogue, new MagicData { Id = Stab, ReCastTime = BuffSeconds }).Should().NotBe(MagicTimingVerdict.OnCooldown);
        sent.Should().Contain(packet => IsPlayStyle(packet, PlayStyleSubOpcode.CooldownReset));
        rogue.Openings.RiposteUntilTicks.Should().BeGreaterThan(_clock.GetUtcNow().UtcTicks);
    }

    [Fact]
    public async Task ADodgeGrantsARiposteOnlyUnderAnEvadingBuff()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9615, out _);

        await tactics.NoteDodgeAsync(rogue);
        rogue.Openings.RiposteUntilTicks.Should().Be(0, "an ordinary dodge is no riposte");

        Hold(rogue, Evade, (BuffType)EvadeBuff, rogue.CharacterId);
        await tactics.NoteDodgeAsync(rogue);
        rogue.Openings.RiposteUntilTicks.Should().BeGreaterThan(_clock.GetUtcNow().UtcTicks);
    }

    [Fact]
    public void AnEvadingBuffRaisesEvasionAndTheStrongerOneTakesOver()
    {
        using var provider = Provider();
        var gameData = provider.GetRequiredService<IGameDataService>();
        var buffs = Buffs(provider);
        gameData.MagicType4Table.Returns(buffs);
        var rogue = Rogue(provider, 9616, out _);
        rogue.RecalculateStatsWithBuffs(gameData);
        var plain = rogue.Stats.TotalEvasionrate;

        Hold(rogue, Evade, (BuffType)EvadeBuff, rogue.CharacterId);
        rogue.ActiveBuffs[Evade].BonusAvoidRate = EvadeRate;
        rogue.RecalculateStatsWithBuffs(gameData);

        rogue.Stats.TotalEvasionrate.Should().BeApproximately(plain * EvadeRate / WholePercent, 0.01f);
        var rules = provider.GetRequiredService<IBuffRules>();
        rules.Blocks(rogue, EvadePlus, buffs[EvadePlus]).Should().BeFalse();
        rules.Blocks(rogue, Evade, buffs[Evade]).Should().BeTrue();
    }

    [Fact]
    public void AMarkMakesTheTargetTakeMoreDamage()
    {
        using var provider = Provider();
        var gameData = provider.GetRequiredService<IGameDataService>();
        var target = Rogue(provider, 9617, out _);
        target.MaxHp = target.Hp = PlayerHp;
        Hold(target, HuntersMark, BuffType.ProhibitInvis, casterId: 1);
        target.ActiveBuffs[HuntersMark].SpecialAmount = MarkPercent;
        target.RecalculateStatsWithBuffs(gameData);

        target.ApplyDamage(Blow).Dealt.Should().Be(Blow * (WholePercent + MarkPercent) / WholePercent);
        target.StealthProhibited.Should().BeTrue();
    }

    [Fact]
    public async Task CursesOnAMonsterRootMarkAndBlindIt()
    {
        using var provider = Provider();
        var crowdControl = provider.GetRequiredService<ICrowdControlService>();
        var buffs = Buffs(provider);
        var rogue = Rogue(provider, 9618, out _);
        var monster = Monster(provider);
        monster.IsMoving = true;

        foreach (var curse in new[] { PinningShot, HuntersMark, BlindingStrafe, CripplingArrow })
        {
            (await crowdControl.TryCurseNpcAsync(rogue, curse, monster.UniqueId, buffs[curse], new int[EffectData], MagicCharge.Prepaid))
                .Should().BeTrue();
        }

        monster.IsMoving.Should().BeFalse("a pinned monster stops at once");
        monster.Ailments.SpeedPercent.Should().Be(0);
        monster.Ailments.MissChance.Should().Be(BlindPercent);
        monster.Ailments.IsControlled(_clock.GetUtcNow().UtcTicks).Should().BeTrue();
        monster.ApplyDamage(Blow).Dealt.Should().Be(Blow * (WholePercent + MarkPercent) / WholePercent);

        _clock.Advance(TimeSpan.FromSeconds(RootSeconds + 1));
        monster.Ailments.Expire(_clock.GetUtcNow().UtcTicks);
        monster.Ailments.SpeedPercent.Should().Be(WholePercent - SlowAmount, "the slow outlasts the root");

        _clock.Advance(TimeSpan.FromMinutes(1));
        monster.Ailments.Expire(_clock.GetUtcNow().UtcTicks);
        monster.Ailments.SpeedPercent.Should().Be(WholePercent);
        monster.Ailments.MissChance.Should().Be(0);
        monster.Ailments.DamageTakenBonus.Should().Be(0);
    }

    [Fact]
    public void ABlindMissesItsShareAndARetailBlindStillStopsTheAttack()
    {
        using var provider = Provider();
        var gameData = provider.GetRequiredService<IGameDataService>();
        var tactics = Tactics(provider);
        var blinded = Rogue(provider, 9619, out _);
        Hold(blinded, BlindingStrafe, BuffType.Blind, casterId: 1);
        blinded.ActiveBuffs[BlindingStrafe].SpecialAmount = Certain;
        blinded.RecalculateStatsWithBuffs(gameData);

        blinded.MissChance.Should().Be(Certain);
        blinded.IsBlinded.Should().BeFalse("a rogue's blind makes attacks miss rather than stopping them");
        tactics.Misses(blinded).Should().BeTrue();

        blinded.ActiveBuffs[BlindingStrafe].SpecialAmount = 0;
        blinded.RecalculateStatsWithBuffs(gameData);
        blinded.IsBlinded.Should().BeTrue();
        blinded.MissChance.Should().Be(0);
    }

    [Fact]
    public void ARootStopsThePlayerAndHasItsOwnGrace()
    {
        using var provider = Provider();
        var gameData = provider.GetRequiredService<IGameDataService>();
        var crowdControl = provider.GetRequiredService<ICrowdControlService>();
        var buffs = Buffs(provider);
        var rogue = Rogue(provider, 9620, out _);
        var target = Rogue(provider, 9621, out _);

        Hold(target, PinningShot, BuffType.Freeze, rogue.CharacterId, speed: NoSpeed);
        target.RecalculateStatsWithBuffs(gameData);
        target.SpeedAmount.Should().Be(0);

        crowdControl.GrantImmunity(rogue, target, buffs[CripplingArrow], SlowSeconds);
        crowdControl.IsImmune(rogue, target, buffs[PinningShot]).Should().BeFalse("a root is its own kind of control");
        crowdControl.GrantImmunity(rogue, target, buffs[PinningShot], RootSeconds);
        crowdControl.IsImmune(rogue, target, buffs[PinningShot]).Should().BeTrue();
    }

    [Fact]
    public async Task LifestealHealsByItsShareOfTheDamage()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9622, out _);
        rogue.MaxHp = PlayerHp;
        rogue.Hp = WoundedHp;

        await tactics.LeechAsync(rogue, Blow);
        rogue.Hp.Should().Be(WoundedHp);

        Hold(rogue, BloodDrain, (BuffType)LifestealBuff, rogue.CharacterId);
        await tactics.LeechAsync(rogue, Blow);
        rogue.Hp.Should().Be(WoundedHp + Drained);
    }

    [Fact]
    public async Task PoisonTicksFromTheArchersAttack()
    {
        using var provider = Provider();
        var gameData = provider.GetRequiredService<IGameDataService>();
        gameData.MagicType3Table.Returns(provider.GetRequiredService<CatalogContentFilter>()
            .FilterOverTime(new Dictionary<int, MagicType3Data>()));
        var rogue = Rogue(provider, 9623, out _);
        rogue.Stats.TotalHit = 1_000;
        var monster = Monster(provider);

        await provider.GetRequiredService<MagicOverTimeService>().ExecuteAsync(
            rogue,
            new MagicData { Id = PoisonArrow, Type1 = (byte)MagicSkillType.OverTime, Moral = (byte)SkillMoral.Enemy },
            PoisonArrow, monster.UniqueId, new int[EffectData], MagicCharge.Prepaid);

        monster.ActiveOverTimeEffects.Should().ContainKey(PoisonArrow);
        monster.ActiveOverTimeEffects[PoisonArrow].TickAmount.Should().BeNegative();
        monster.Hp.Should().Be(MonsterHp, "poison deals nothing up front");
    }

    [Fact]
    public async Task ShadowStepReachesTheTargetAndSetsUpAnAmbush()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9624, out _);
        var monster = Monster(provider);
        monster.X = rogue.X + StepReach - 1;
        monster.TargetUserId = rogue.CharacterId;

        (await tactics.TryMoveAsync(rogue, ShadowStep, monster.UniqueId, new int[EffectData], MagicCharge.Prepaid))
            .Should().BeTrue();

        rogue.X.Should().BeGreaterThan(StandX + Step);
        monster.TargetUserId = rogue.CharacterId;
        tactics.ClaimOpening(rogue, Spike, monster).Conditions.Should().Be(1, "the step counts as an ambush");
    }

    [Fact]
    public async Task ShadowStepRefusesATargetOutOfReach()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9625, out var sent);
        var monster = Monster(provider);
        monster.X = rogue.X + StepReach * 3;

        await tactics.TryMoveAsync(rogue, ShadowStep, monster.UniqueId, new int[EffectData], MagicCharge.Prepaid);

        rogue.X.Should().Be(StandX);
        sent.Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS);
    }

    [Fact]
    public async Task ATumbleRollsBackAndShakesOffASlow()
    {
        using var provider = Provider();
        var tactics = Tactics(provider);
        var rogue = Rogue(provider, 9626, out _);
        rogue.Direction = 0;
        Hold(rogue, CripplingArrow, BuffType.Speed, casterId: 1, speed: WholePercent - SlowAmount);

        (await tactics.TryMoveAsync(rogue, Tumble, rogue.CharacterId, new int[EffectData], MagicCharge.Prepaid))
            .Should().BeTrue();

        rogue.Z.Should().BeApproximately(StandZ - LeapReach, LeapTolerance, "a heading of zero faces +Z, so the roll goes to -Z");
        rogue.ActiveBuffs.Should().NotContainKey(CripplingArrow);
        rogue.Openings.TumbleUntilTicks.Should().BeGreaterThan(_clock.GetUtcNow().UtcTicks);
    }

    [Fact]
    public async Task VanishHidesShakesOffASlowAndLosesTheMonsters()
    {
        using var provider = Provider();
        StealthRows(provider);
        var rogue = Rogue(provider, 9627, out _);
        var monster = Monster(provider);
        provider.GetRequiredService<ICombatLifecycleService>().SetNpcAggro(monster, rogue);
        Hold(rogue, CripplingArrow, BuffType.Speed, casterId: 1, speed: WholePercent - SlowAmount);

        await Status(provider).ExecuteAsync(
            rogue, new MagicData { Id = Vanish, Type1 = (byte)MagicSkillType.Stealth, Moral = (byte)SkillMoral.Self },
            MagicSkillType.Stealth, Vanish, rogue.CharacterId, new int[EffectData], MagicCharge.Prepaid);

        rogue.IsInvisible.Should().BeTrue();
        rogue.ActiveBuffs.Should().NotContainKey(CripplingArrow);
        monster.TargetUserId.Should().NotBe(rogue.CharacterId);
    }

    [Fact]
    public async Task StealthHidesThePartyAroundTheRogue()
    {
        using var provider = Provider();
        StealthRows(provider);
        var sessions = provider.GetRequiredService<SessionManager>();
        var rogue = Rogue(provider, 9628, out _);
        var ally = Rogue(provider, 9629, out _);
        var stranger = Rogue(provider, 9630, out _);
        var party = sessions.Parties.CreateParty((short)rogue.CharacterId);
        party.MemberIds[1] = (short)ally.CharacterId;
        rogue.PartyIndex = ally.PartyIndex = party.Index;
        rogue.IsPartyLeader = true;

        await Status(provider).ExecuteAsync(
            rogue, new MagicData { Id = PartyStealth, Type1 = (byte)MagicSkillType.Stealth, Moral = (byte)SkillMoral.Self },
            MagicSkillType.Stealth, PartyStealth, rogue.CharacterId, new int[EffectData], MagicCharge.Prepaid);

        rogue.IsInvisible.Should().BeTrue();
        ally.IsInvisible.Should().BeTrue();
        stranger.IsInvisible.Should().BeFalse();
        ally.ActiveBuffs[PartyStealth].Duration.Should().Be(PartyStealthSeconds);
    }

    [Fact]
    public async Task AMarkLandingOnAHiddenEnemyBringsItOut()
    {
        using var provider = Provider();
        provider.GetRequiredService<IGameDataService>().MagicType4Table.Returns(Buffs(provider));
        var rogue = Rogue(provider, 9631, out _);
        var target = Rogue(provider, 9632, out _);
        rogue.ArenaId = target.ArenaId = ArenaZones.MoradonPersonArena;
        rogue.SightRadius = StepReach;
        target.Invisibility = InvisibilityType.DispelOnAttack;

        await Status(provider).ExecuteAsync(
            rogue, new MagicData { Id = HuntersMark, Type1 = (byte)MagicSkillType.Ranged, Type2 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.Enemy },
            MagicSkillType.Buff, HuntersMark, target.CharacterId, new int[EffectData], MagicCharge.Prepaid);

        target.ActiveBuffs.Should().ContainKey(HuntersMark);
        target.IsInvisible.Should().BeFalse();
    }

    [Fact]
    public async Task AFinisherTellsTheRogueHowManyOpeningsItCaught()
    {
        using var provider = Provider();
        var rogue = Rogue(provider, 9633, out var sent);
        rogue.Stats.TotalHit = 1_000;
        var monster = Monster(provider);
        monster.X = rogue.X + 1;

        await provider.GetRequiredService<MagicMeleeService>().ExecuteAsync(
            rogue, new MagicData { Id = Spike, Type1 = (byte)MagicSkillType.Melee }, Spike, monster.UniqueId,
            new int[EffectData], MagicCharge.Prepaid);

        var opening = sent.Single(packet => IsPlayStyle(packet, PlayStyleSubOpcode.Opening));
        opening.ReadInt().Should().Be(monster.UniqueId);
        opening.ReadByte().Should().Be(1, "the monster had not noticed the rogue");
    }

    private ServiceProvider Provider()
    {
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.GetCoefficient(Arg.Any<short>()).Returns(call => CreateBasicCoefficient(call.Arg<short>()));
                gameData.GetMagic(Arg.Any<int>()).Returns(call => new MagicData { Id = call.Arg<int>() });
                gameData.MagicType1Table.Returns(new Dictionary<int, MagicType1Data>
                {
                    [Spike] = new() { Id = Spike, Hit = SpikeHit, AddDamage = SpikeTrueDamage, HitRate = WholePercent },
                });
                gameData.GetItem(Dagger).Returns(new ItemData { Num = Dagger, Kind = (byte)ItemKind.Dagger, Slot = OneHanded });
                gameData.GetItem(Bow).Returns(new ItemData { Num = Bow, Kind = (byte)ItemKind.Bow, Slot = TwoHandedLeft });
                gameData.GetItem(Shield).Returns(new ItemData { Num = Shield, Kind = (byte)ItemKind.Shield, Slot = OneHanded });
            },
            settings =>
            {
                settings.PlayStyles.Enabled = true;
                settings.PlayStyles.CrowdControlImmunitySeconds = ImmunitySeconds;
                settings.PlayStyles.Openings.HitPerCondition = OpeningHit;
                settings.PlayStyles.Openings.MaxConditions = MaxConditions;
                settings.PlayStyles.Openings.BehindArcDegrees = BehindArc;
                settings.PlayStyles.Openings.AmbushSeconds = AmbushSeconds;
                settings.PlayStyles.Openings.RiposteSeconds = RiposteSeconds;
                settings.PlayStyles.Openings.TumbleSeconds = TumbleSeconds;
                settings.Catalog.Enabled = true;
                settings.Catalog.Directory = _catalogRoot;
            },
            services => services.AddSingleton<TimeProvider>(_clock));

        WriteItems();
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile), $$"""
            [
              { "Id": {{Stab}}, "Class": "Rogue", "Page": "Style", "Style": "RogueAssassin", "Requirement": 1,
                "Chain": "RogueQuick", "Stance": "Dagger", "Cooldown": 15, "Strike": { "Hit": {{StabHit}} } },
              { "Id": {{Spike}}, "Class": "Rogue", "Page": "Style", "Style": "RogueAssassin", "Requirement": 1,
                "Chain": "RogueFinisher", "Stance": "Dagger", "Finisher": true,
                "Strike": { "Hit": {{SpikeHit}}, "TrueDamage": {{SpikeTrueDamage}} } },
              { "Id": {{CripplingArrow}}, "Class": "Rogue", "Page": "Style", "Style": "RogueAssassin", "Requirement": 1,
                "Stance": "Bow", "CooldownGroup": "RogueArrow", "Strike": { "Hit": {{ArrowHit}} },
                "Curse": { "Kind": "Slow", "Duration": {{SlowSeconds}}, "Amount": {{SlowAmount}}, "Resist": "Cold" } },
              { "Id": {{PoisonArrow}}, "Class": "Rogue", "Page": "Style", "Style": "RogueAssassin", "Requirement": 1,
                "Stance": "Bow", "CooldownGroup": "RogueArrow", "Strike": { "Hit": {{PoisonHit}} },
                "Curse": { "Kind": "Poison", "Duration": {{PoisonSeconds}}, "Amount": {{PoisonPercent}} } },
              { "Id": {{HuntersMark}}, "Class": "Rogue", "Page": "Style", "Style": "RogueAssassin", "Requirement": 1,
                "Stance": "Bow", "CooldownGroup": "RogueArrow", "Strike": { "Hit": {{ArrowHit}} },
                "Curse": { "Kind": "Mark", "Duration": {{MarkSeconds}}, "Amount": {{MarkPercent}} } },
              { "Id": {{PinningShot}}, "Class": "Rogue", "Page": "Style", "Style": "RogueAssassin", "Requirement": 1,
                "Stance": "Bow", "CooldownGroup": "RogueArrow", "Strike": { "Hit": {{ArrowHit}} },
                "Curse": { "Kind": "Root", "Duration": {{RootSeconds}}, "Resist": "Cold" } },
              { "Id": {{BlindingStrafe}}, "Class": "Rogue", "Page": "Style", "Style": "RogueAssassin", "Requirement": 1,
                "Stance": "Bow", "CooldownGroup": "RogueArrow", "Strike": { "Hit": {{ArrowHit}} },
                "Curse": { "Kind": "Blind", "Duration": {{BlindSeconds}}, "Amount": {{BlindPercent}} } },
              { "Id": {{ShadowStep}}, "Class": "Rogue", "Page": "Style", "Style": "RogueAssassin", "Requirement": 1,
                "Dash": {{StepReach}} },
              { "Id": {{Tumble}}, "Class": "Rogue", "Page": "Style", "Style": "RogueUtility", "Requirement": 1,
                "Leap": {{LeapReach}} },
              { "Id": {{Evade}}, "Class": "Rogue", "Page": "Style", "Style": "RogueUtility", "Requirement": 1,
                "Buff": { "BuffType": {{EvadeBuff}}, "Duration": 8, "Evasion": {{EvadeRate}}, "Riposte": true } },
              { "Id": {{EvadePlus}}, "Class": "Rogue", "Page": "Style", "Style": "RogueUtility", "Requirement": 1,
                "Buff": { "BuffType": {{EvadeBuff}}, "Duration": 8, "Evasion": {{EvadePlusRate}}, "Riposte": true, "Resets": "RogueQuick" } },
              { "Id": {{Parry}}, "Class": "Rogue", "Page": "Style", "Style": "RogueUtility", "Requirement": 1, "Stance": "Shield",
                "Buff": { "BuffType": {{ParryBuff}}, "Duration": 2, "Parry": true, "Resets": "RogueQuick" } },
              { "Id": {{BloodDrain}}, "Class": "Rogue", "Page": "Style", "Style": "RogueUtility", "Requirement": 1,
                "Buff": { "BuffType": {{LifestealBuff}}, "Duration": {{BuffSeconds}}, "Lifesteal": {{LifestealPercent}} } },
              { "Id": {{KillingIntent}}, "Class": "Rogue", "Page": "Mastery", "Requirement": 1,
                "Buff": { "BuffType": {{IntentBuff}}, "Duration": {{BuffSeconds}}, "Exposes": true } },
              { "Id": {{Hide}}, "Class": "Rogue", "Page": "Style", "Style": "RogueUtility", "Requirement": 1,
                "Stealth": { "Duration": {{HideSeconds}} } },
              { "Id": {{PartyStealth}}, "Class": "Rogue", "Page": "Style", "Style": "RogueUtility", "Requirement": 1,
                "Stealth": { "Duration": {{PartyStealthSeconds}}, "Party": true } },
              { "Id": {{Vanish}}, "Class": "Rogue", "Page": "Mastery", "Requirement": 1,
                "Stealth": { "Duration": {{VanishSeconds}}, "Vanish": true } }
            ]
            """);
        provider.GetRequiredService<CatalogContentFilter>().FilterItems(new Dictionary<int, ItemData>());
        return provider;
    }

    private void WriteItems()
    {
        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Weapons.json"), $$"""
            [
              { "Id": {{Dagger}}, "Style": "RogueAssassin", "Tier": 1 },
              { "Id": {{Bow}}, "Style": "RogueAssassin", "Tier": 1 },
              { "Id": {{Shield}}, "Tier": 1 }
            ]
            """);
    }

    private UserSession Rogue(ServiceProvider provider, int characterId, out List<Packet> sent)
    {
        var rogue = Player(provider, characterId, out sent);
        rogue.Class = KarusRogue;
        rogue.Level = RogueLevel;
        return rogue;
    }

    private static void Equip(ServiceProvider provider, UserSession rogue, int right, int left, bool shieldRaised = false)
    {
        Place(rogue, InventoryConstants.RightHand, right);
        Place(rogue, InventoryConstants.LeftHand, left);
        Place(rogue, InventoryConstants.ShieldSlot, Shield);
        rogue.ShieldRaised = shieldRaised;
        rogue.RecalculateStatsWithBuffs(provider.GetRequiredService<IGameDataService>());
    }

    private static void Place(UserSession rogue, int slot, int itemId)
    {
        rogue.Inventory[slot].ItemId = itemId;
        rogue.Inventory[slot].Count = 1;
    }

    private static void FaceAwayFrom(UserSession target, UserSession attacker)
    {
        attacker.Z = target.Z - Step;
        target.Direction = (short)Facing;
    }

    private static void FaceToward(UserSession target, UserSession attacker)
    {
        attacker.Z = target.Z - Step;
        target.Direction = (short)FacingAway;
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

    private static void StealthRows(ServiceProvider provider)
    {
        var rows = provider.GetRequiredService<CatalogContentFilter>().FilterStealth(new[] { Hide, PartyStealth, Vanish }.ToDictionary(
            id => id,
            id => new MagicType9Data { Id = id, StateChange = (byte)MagicStealthType.DispelOnMove }));
        provider.GetRequiredService<IGameDataService>().MagicType9Table.Returns(rows);
        provider.GetRequiredService<IGameDataService>().GetMagic(Arg.Any<int>()).Returns(call => new MagicData
        {
            Id = call.Arg<int>(),
            Type1 = (byte)(rows.ContainsKey(call.Arg<int>()) ? MagicSkillType.Stealth : MagicSkillType.None),
        });
    }

    private static void Hold(UserSession player, int skillId, BuffType buffType, int casterId, short speed = WholePercent) =>
        player.ActiveBuffs[skillId] = new ActiveBuff
        {
            MagicId = skillId,
            CasterId = casterId,
            BuffType = buffType,
            BonusSpeed = speed,
            ExpireTicks = DateTime.UtcNow.AddMinutes(1).Ticks,
        };

    private static bool IsPlayStyle(Packet packet, PlayStyleSubOpcode sub)
    {
        packet.ResetOffset();
        return packet.GetOpcode() == (byte)GameOpcodes.GS_PLAY_STYLE && packet.ReadByte() == (byte)sub;
    }

    private static IReadOnlyDictionary<int, MagicType4Data> Buffs(ServiceProvider provider) =>
        provider.GetRequiredService<CatalogContentFilter>().FilterBuffs(new Dictionary<int, MagicType4Data>());

    private static MagicData Magic(int skillId) => new() { Id = skillId };

    private static ICombatTactics Tactics(ServiceProvider provider) => provider.GetRequiredService<ICombatTactics>();

    private static IMagicStatusEffectService Status(ServiceProvider provider) =>
        provider.GetRequiredService<IMagicStatusEffectService>();
}
