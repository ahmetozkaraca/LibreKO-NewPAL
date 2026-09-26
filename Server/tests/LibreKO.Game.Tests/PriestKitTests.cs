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
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class PriestKitTests : EconomyTestBase, IDisposable
{
    private const int Stroke = 101001;
    private const int Smite = 111511;
    private const int Renew = 111503;
    private const int GreaterRenew = 111548;
    private const int Sanctuary = 112570;
    private const int HolyGround = 112580;
    private const int Prayer = 111557;
    private const int Resurrection = 111733;
    private const int VitalityPlus = 111633;
    private const int StoneSkinPlus = 111630;
    private const int WardPlus = 111636;
    private const int Frailty = 111703;
    private const int Sunder = 111715;
    private const int Hex = 111724;
    private const int DivineShield = 112820;
    private const int GuardianAngel = 112825;
    private const int Devotion = 112826;
    private const int Salvation = 112676;

    private const short KarusPriest = 104;
    private const byte PriestLevel = 80;
    private const short RenewPercent = 12;
    private const short GreaterRenewPercent = 30;
    private const short SanctuaryPercent = 15;
    private const short HolyGroundPercent = 35;
    private const short PrayerPercent = 12;
    private const byte MendSeconds = 10;
    private const byte MendTicks = 5;
    private const byte SanctuaryRadius = 5;
    private const byte HolyGroundRadius = 7;
    private const byte PrayerRadius = 10;
    private const short RevivePercent = 20;
    private const short VitalityPct = 120;
    private const short StoneSkinPct = 120;
    private const short WardResist = 40;
    private const short FrailtyCut = 30;
    private const short SunderCut = 10;
    private const short HexCut = 20;
    private const short ShieldPercent = 15;
    private const short RescuePercent = 10;
    private const short DevotionBoost = 20;
    private const short SalvationCut = 30;
    private const short SmiteHit = 80;
    private const short Lifesteal = 10;
    private const short Recovery = 10;
    private const int LayoutFixedBytes = 37;
    private const int EffectData = 7;
    private const int CentreX = 0;
    private const int CentreZ = 2;
    private const int PartyHp = 1_000;
    private const int WoundedHp = 500;
    private const int MonsterHp = 100_000;
    private const int MonsterAc = 400;
    private const short WholePercent = 100;
    private const float OutOfCircle = 20f;
    private const byte ForeignPage = 3;
    private const float SureHit = 10_000f;
    private const int SwingsPastTheRetailMiss = 20;

    private static readonly int[] AllSkills =
    [
        Stroke, Smite, Renew, GreaterRenew, Sanctuary, HolyGround, Prayer, Resurrection, VitalityPlus, StoneSkinPlus,
        WardPlus, Frailty, Sunder, Hex, DivineShield, GuardianAngel, Devotion, Salvation,
    ];

    private readonly string _catalogRoot = Path.Combine(Path.GetTempPath(), "libreko-priest-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new();

    public void Dispose()
    {
        if (Directory.Exists(_catalogRoot))
            Directory.Delete(_catalogRoot, recursive: true);
    }

    [Fact]
    public void HealsRevivalsAndBlessingsTakeTheirTargetsFromTheCatalog()
    {
        using var provider = Provider();
        var magic = FilteredMagic(provider);
        var overTime = provider.GetRequiredService<CatalogContentFilter>().FilterOverTime(new Dictionary<int, MagicType3Data>());

        magic[Renew].PrimaryType.Should().Be(MagicSkillType.OverTime);
        ((SkillMoral)magic[Renew].Moral).Should().Be(SkillMoral.FriendWithMe);
        ((SkillMoral)magic[Sanctuary].Moral).Should().Be(SkillMoral.AreaFriend, "a sanctuary is placed on the ground");
        ((SkillMoral)magic[Prayer].Moral).Should().Be(SkillMoral.PartyAll);
        magic[Resurrection].PrimaryType.Should().Be(MagicSkillType.Special);
        ((SkillMoral)magic[Resurrection].Moral).Should().Be(SkillMoral.CorpseFriend);
        magic[Resurrection].UseItem.Should().Be(0, "no priest skill needs an item");
        ((SkillMoral)magic[VitalityPlus].Moral).Should().Be(SkillMoral.FriendWithMe, "a blessing can be given to one ally");
        ((SkillMoral)magic[Devotion].Moral).Should().Be(SkillMoral.PartyAll);
        overTime[Renew].TimeDamage.Should().Be(RenewPercent);
        overTime[Renew].Duration.Should().Be(MendSeconds);
        overTime[Sanctuary].Radius.Should().Be(SanctuaryRadius);
    }

    [Fact]
    public void BlessingsAndCursesGetTheirOwnSlots()
    {
        using var provider = Provider();
        var buffs = Buffs(provider);

        buffs[VitalityPlus].BuffType.Should().Be((byte)BuffType.HpMp);
        buffs[VitalityPlus].MaxHPPct.Should().Be((byte)VitalityPct);
        buffs[StoneSkinPlus].BuffType.Should().Be((byte)BuffType.WeaponAc, "it stacks with a warrior's own guard");
        buffs[WardPlus].BuffType.Should().Be((byte)BuffType.Warding, "it stacks with a warrior's own ward");
        buffs[WardPlus].MagicR.Should().Be(WardResist);
        buffs[Frailty].BuffType.Should().Be((byte)BuffType.Frailty);
        buffs[Frailty].SpecialAmount.Should().Be(FrailtyCut);
        buffs[Sunder].AcPct.Should().Be((short)(WholePercent - SunderCut));
        buffs[Hex].FireR.Should().Be((short)-HexCut);
        buffs[DivineShield].SpecialAmount.Should().Be(ShieldPercent);
        new[] { VitalityPlus, StoneSkinPlus, WardPlus, DivineShield, GuardianAngel, Devotion, Salvation }
            .Should().OnlyContain(id => MagicBuffClassifier.IsBuff(buffs[id]));
        new[] { Frailty, Sunder, Hex }.Should().OnlyContain(id => !MagicBuffClassifier.IsBuff(buffs[id]));
    }

    [Fact]
    public void APriestSkillHoldsBackEveryOtherPriestSkillForASecond()
    {
        using var provider = Provider();
        var timing = provider.GetRequiredService<IMagicTimingService>();
        var priest = Priest(provider, 9701, out _);

        timing.OnCastAccepted(priest, new MagicData { Id = Smite });

        timing.CheckCasting(priest, new MagicData { Id = Renew }).Should().Be(MagicTimingVerdict.OnCooldown);
        _clock.Advance(TimeSpan.FromSeconds(Recovery / 10.0));
        timing.CheckCasting(priest, new MagicData { Id = Renew }).Should().Be(MagicTimingVerdict.Allowed);
        timing.CheckCasting(priest, new MagicData { Id = Stroke }).Should().Be(MagicTimingVerdict.Allowed);
    }

    [Fact]
    public void ARefundedCastGivesTheLockBack()
    {
        using var provider = Provider();
        var timing = provider.GetRequiredService<IMagicTimingService>();
        var priest = Priest(provider, 9702, out _);

        timing.OnCastAccepted(priest, new MagicData { Id = Smite });
        timing.RefundCooldown(priest, Smite);
        _clock.Advance(TimeSpan.FromSeconds(Recovery / 10.0 / 2));

        timing.CheckCasting(priest, new MagicData { Id = Renew }).Should().Be(MagicTimingVerdict.Allowed);
    }

    [Fact]
    public async Task RenewMendsInPulsesAndHealingTakenScalesThem()
    {
        using var provider = Provider();
        var priest = Priest(provider, 9703, out _);
        var ally = Wounded(provider, 9704);

        (await Healing(provider).TryCastAsync(priest, Renew, ally.CharacterId, new int[EffectData], MagicCharge.Prepaid))
            .Should().BeTrue();

        var mend = ally.ActiveOverTimeEffects[Renew];
        mend.TickLimit.Should().Be(MendTicks);
        mend.TickAmount.Should().Be((short)(PartyHp * RenewPercent / WholePercent / MendTicks));
        mend.Slot.Should().Be(HealSlot.Single);

        await Tick(provider);
        ally.Hp.Should().Be((short)(WoundedHp + mend.TickAmount));

        ally.HealingTakenPct = WholePercent - FrailtyCut;
        await Tick(provider);
        ally.Hp.Should().Be((short)(WoundedHp + mend.TickAmount + mend.TickAmount * (WholePercent - FrailtyCut) / WholePercent));
    }

    [Fact]
    public async Task AWeakerMendIsRefusedWithAReplyWhileAStrongerOneRuns()
    {
        using var provider = Provider();
        var priest = Priest(provider, 9705, out var sent);
        var ally = Wounded(provider, 9706);
        var healing = Healing(provider);

        await healing.TryCastAsync(priest, GreaterRenew, ally.CharacterId, new int[EffectData], MagicCharge.Prepaid);
        sent.Clear();
        await healing.TryCastAsync(priest, Renew, ally.CharacterId, new int[EffectData], MagicCharge.Prepaid);

        ally.ActiveOverTimeEffects.Keys.Should().Equal(GreaterRenew);
        sent.Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS);
    }

    [Fact]
    public async Task AStrongerMendReplacesAWeakerOne()
    {
        using var provider = Provider();
        var priest = Priest(provider, 9707, out _);
        var ally = Wounded(provider, 9708);
        var healing = Healing(provider);

        await healing.TryCastAsync(priest, Renew, ally.CharacterId, new int[EffectData], MagicCharge.Prepaid);
        await healing.TryCastAsync(priest, GreaterRenew, ally.CharacterId, new int[EffectData], MagicCharge.Prepaid);

        ally.ActiveOverTimeEffects.Keys.Should().Equal(GreaterRenew);
    }

    [Fact]
    public async Task PrayerMendsOnlyThePartyAroundThePriest()
    {
        using var provider = Provider();
        var priest = Priest(provider, 9709, out _);
        var ally = Wounded(provider, 9710);
        var stranger = Wounded(provider, 9711);
        Party(provider, priest, ally);

        await Healing(provider).TryCastAsync(priest, Prayer, MagicTargetingService.AreaTargetId, Centre(priest.X, priest.Z), MagicCharge.Prepaid);

        ally.ActiveOverTimeEffects[Prayer].Slot.Should().Be(HealSlot.Area);
        ally.ActiveOverTimeEffects[Prayer].Percent.Should().Be(PrayerPercent);
        priest.ActiveOverTimeEffects.Should().ContainKey(Prayer);
        stranger.ActiveOverTimeEffects.Should().BeEmpty();
    }

    [Fact]
    public async Task ASanctuaryMendsThePartyStandingInItEveryTwoSeconds()
    {
        using var provider = Provider();
        var priest = Priest(provider, 9712, out var sent);
        var inside = Wounded(provider, 9713);
        var outside = Wounded(provider, 9714);
        var stranger = Wounded(provider, 9715);
        outside.X += OutOfCircle;
        Party(provider, priest, inside, outside);
        var grounds = provider.GetRequiredService<HealingGroundService>();

        await Healing(provider).TryCastAsync(priest, Sanctuary, MagicTargetingService.AreaTargetId, Centre(StandX, StandZ), MagicCharge.Prepaid);
        var pulse = PartyHp * SanctuaryPercent / WholePercent / MendTicks;

        sent.Should().Contain(packet => IsPlayStyle(packet, PlayStyleSubOpcode.Sanctuary));
        await grounds.ProcessTickAsync(_clock.GetUtcNow().UtcTicks);
        inside.Hp.Should().Be((short)WoundedHp, "the first pulse comes after two seconds");

        for (var pulses = 1; pulses <= MendTicks + 1; pulses++)
        {
            _clock.Advance(TimeSpan.FromSeconds(Mending.TickSeconds));
            await grounds.ProcessTickAsync(_clock.GetUtcNow().UtcTicks);
        }

        inside.Hp.Should().Be((short)(WoundedHp + pulse * MendTicks), "the circle pulses five times and then fades");
        outside.Hp.Should().Be((short)WoundedHp);
        stranger.Hp.Should().Be((short)WoundedHp, "only the priest's party is mended");
    }

    [Fact]
    public async Task TwoSanctuariesDoNotStackOnOneTarget()
    {
        using var provider = Provider();
        var first = Priest(provider, 9716, out _);
        var second = Priest(provider, 9717, out _);
        var ally = Wounded(provider, 9718);
        Party(provider, first, second, ally);
        var grounds = provider.GetRequiredService<HealingGroundService>();
        var healing = Healing(provider);

        await healing.TryCastAsync(first, HolyGround, MagicTargetingService.AreaTargetId, Centre(StandX, StandZ), MagicCharge.Prepaid);
        await healing.TryCastAsync(second, Sanctuary, MagicTargetingService.AreaTargetId, Centre(StandX, StandZ), MagicCharge.Prepaid);
        _clock.Advance(TimeSpan.FromSeconds(Mending.TickSeconds));
        await grounds.ProcessTickAsync(_clock.GetUtcNow().UtcTicks);

        ally.Hp.Should().Be((short)(WoundedHp + PartyHp * HolyGroundPercent / WholePercent / MendTicks), "only the stronger circle mends");
    }

    [Fact]
    public void FrailtySwitchesOffHealthBlessingsAndCutsHealing()
    {
        using var provider = Provider();
        var ally = Priest(provider, 9719, out _);
        Recalculate(provider, ally);
        var bare = ally.MaxHp;

        Hold(ally, VitalityPlus, BuffType.HpMp, buff => buff.BonusMaxHpPct = (byte)VitalityPct);
        Recalculate(provider, ally);
        ally.MaxHp.Should().BeGreaterThan(bare);

        Hold(ally, Frailty, BuffType.Frailty, buff => buff.SpecialAmount = FrailtyCut);
        Hold(ally, Devotion, BuffType.HealingBoost, buff => buff.SpecialAmount = DevotionBoost);
        Recalculate(provider, ally);

        ally.MaxHp.Should().Be(bare);
        ally.HealingTakenPct.Should().Be((short)(WholePercent - FrailtyCut + DevotionBoost));
    }

    [Fact]
    public void SunderAndHexSwitchOffTheirBlessingsButKeepTheirOwnCuts()
    {
        using var provider = Provider();
        var ally = Priest(provider, 9720, out _);
        Recalculate(provider, ally);
        var bareAc = ally.Stats.TotalAc;
        var bareResist = ally.Stats.MagicR;

        Hold(ally, StoneSkinPlus, BuffType.WeaponAc, buff => buff.BonusAc = MonsterAc);
        Hold(ally, WardPlus, BuffType.Warding, buff => buff.BonusMagicR = WardResist);
        Recalculate(provider, ally);
        ally.Stats.TotalAc.Should().Be((short)(bareAc + MonsterAc));
        ally.Stats.MagicR.Should().Be((short)(bareResist + WardResist));

        Hold(ally, Sunder, BuffType.Sunder, buff => buff.BonusAcPct = WholePercent - SunderCut);
        Hold(ally, Hex, BuffType.Hex, buff => buff.BonusMagicR = -HexCut);
        Recalculate(provider, ally);

        ally.Stats.TotalAc.Should().Be((short)(bareAc * (WholePercent - SunderCut) / WholePercent));
        ally.Stats.MagicR.Should().Be((short)(bareResist - HexCut));
    }

    [Fact]
    public async Task DivineShieldSoaksDamageUntilItBreaks()
    {
        using var provider = Provider();
        provider.GetRequiredService<IGameDataService>().MagicType4Table.Returns(Buffs(provider));
        var priest = Priest(provider, 9721, out _);
        var ally = Wounded(provider, 9722);

        await Status(provider).ExecuteAsync(
            priest, new MagicData { Id = DivineShield, Type1 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.FriendWithMe },
            MagicSkillType.Buff, DivineShield, ally.CharacterId, new int[EffectData], MagicCharge.Prepaid);
        ally.MaxHp = PartyHp;
        ally.Hp = (short)PartyHp;
        var pool = ally.ActiveBuffs[DivineShield].SpecialAmount;
        pool.Should().Be(PartyHp * ShieldPercent / WholePercent);

        ally.ApplyDamage(pool - 1).Dealt.Should().Be(0);
        ally.ApplyDamage(pool).Dealt.Should().Be(pool - 1, "only one point of the shield was left");
        ally.ActiveBuffs[DivineShield].IsExpired.Should().BeTrue("a broken shield leaves at the next expiry pass");
    }

    [Fact]
    public void GuardianAngelLeavesTheAllyStandingOnce()
    {
        using var provider = Provider();
        var ally = Wounded(provider, 9723);
        Hold(ally, GuardianAngel, BuffType.DeathWard, buff => buff.SpecialAmount = RescuePercent);
        ally.DeathWardPct = (byte)RescuePercent;

        var saved = ally.ApplyDamage(PartyHp * 2);
        saved.Killed.Should().BeFalse();
        ally.Hp.Should().Be((short)(PartyHp * RescuePercent / WholePercent));
        ally.ActiveBuffs[GuardianAngel].IsExpired.Should().BeTrue();

        ally.ApplyDamage(PartyHp * 2).Killed.Should().BeTrue("the angel saves only once");
    }

    [Fact]
    public void SalvationCutsTheDamageTaken()
    {
        using var provider = Provider();
        var ally = Wounded(provider, 9724);
        ally.DamageTakenCut = (byte)SalvationCut;

        ally.ApplyDamage(WholePercent).Dealt.Should().Be(WholePercent - SalvationCut);
    }

    [Fact]
    public async Task SmiteHealsThePriestForAShareOfItsDamage()
    {
        using var provider = Provider();
        var priest = Priest(provider, 9725, out _);
        priest.Hp = (short)(FullHp / 2);
        priest.Stats.TotalHit = 1_000;
        priest.Stats.TotalHitrate = SureHit;
        var monster = Monster(provider);

        for (var swing = 0; swing < SwingsPastTheRetailMiss && monster.Hp == MonsterHp; swing++)
        {
            await provider.GetRequiredService<MagicMeleeService>().ExecuteAsync(
                priest, new MagicData { Id = Smite, Type1 = (byte)MagicSkillType.Melee }, Smite, monster.UniqueId,
                new int[EffectData], MagicCharge.Prepaid);
        }

        var dealt = MonsterHp - monster.Hp;
        dealt.Should().BePositive();
        priest.Hp.Should().Be((short)Math.Min(FullHp, FullHp / 2 + dealt * Lifesteal / WholePercent));
    }

    [Fact]
    public async Task ResurrectionRaisesTheAllyWithItsShareOfHealth()
    {
        using var provider = Provider();
        provider.GetRequiredService<IGameDataService>().MagicType5Table.Returns(new Dictionary<int, MagicType5Data>
        {
            [Resurrection] = new() { Id = Resurrection, Type = (byte)SpecialMagicType.Resurrection },
        });
        var priest = Priest(provider, 9726, out _);
        var fallen = Wounded(provider, 9727);
        fallen.Hp = 0;

        await Status(provider).ExecuteAsync(
            priest, new MagicData { Id = Resurrection, Type1 = (byte)MagicSkillType.Special, Moral = (byte)SkillMoral.CorpseFriend },
            MagicSkillType.Special, Resurrection, fallen.CharacterId, new int[EffectData], MagicCharge.Prepaid);

        fallen.Hp.Should().Be((short)(PartyHp * RevivePercent / WholePercent));
    }

    [Fact]
    public void MonstersFeelTheCursesToo()
    {
        using var provider = Provider();
        var monster = Monster(provider);
        monster.Hp = MonsterHp / 2;
        var until = _clock.GetUtcNow().AddMinutes(1).UtcTicks;

        monster.Ailments.Frail(FrailtyCut, until);
        monster.Ailments.Hex(HexCut, until);

        monster.Heal(WholePercent).Should().Be(WholePercent - FrailtyCut);
        monster.Ailments.ResistCut.Should().Be(HexCut);
        monster.Ailments.Expire(until);
        monster.Ailments.ResistCut.Should().Be(0);
        monster.Ailments.HealingCut.Should().Be(0);
    }

    [Fact]
    public void TheLayoutTellsTheClientHowEachSkillTargetsAndLocks()
    {
        using var provider = Provider();
        var magic = FilteredMagic(provider);
        provider.GetRequiredService<IGameDataService>().GetMagic(Arg.Any<int>()).Returns(call => magic[call.Arg<int>()]);
        var priest = Priest(provider, 9728, out _);
        var warrior = Wounded(provider, 9729);
        warrior.Class = 101;

        var own = ReadLayout(Styles(provider).BuildLoginPackets(priest)[0]);
        var foreign = ReadLayout(Styles(provider).BuildLoginPackets(warrior)[0]);

        own[Sanctuary].Moral.Should().Be((byte)SkillMoral.AreaFriend);
        own[Sanctuary].Radius.Should().Be(SanctuaryRadius);
        own[Prayer].Radius.Should().Be(PrayerRadius);
        own[Smite].Recovery.Should().Be(Recovery);
        own[Smite].RecoveryKey.Should().Be(own[Renew].RecoveryKey).And.BeNegative();
        own[Stroke].Recovery.Should().Be(0);
        foreign[VitalityPlus].Page.Should().Be(ForeignPage, "a warrior needs the icon and name of a blessing it receives");
        foreign.Should().NotContainKey(Smite);
    }

    [Fact]
    public void EveryPriestPageStaysOpenWhateverTheWeapon()
    {
        using var provider = Provider();
        var styles = Styles(provider);
        var priest = Priest(provider, 9730, out _);

        styles.ActiveStyle(priest).Should().Be(WeaponStyle.None);
        styles.IsUsable(priest, WeaponStyle.PriestHealer).Should().BeTrue();
        styles.IsUsable(priest, WeaponStyle.PriestBattle).Should().BeTrue();
        styles.IsLearned(priest, new MagicData { Id = Renew }).Should().BeTrue();
        styles.IsLearned(priest, new MagicData { Id = Frailty }).Should().BeTrue();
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
                    [Smite] = new() { Id = Smite, Hit = SmiteHit, HitRate = WholePercent },
                });
            },
            settings =>
            {
                settings.PlayStyles.Enabled = true;
                settings.Catalog.Enabled = true;
                settings.Catalog.Directory = _catalogRoot;
            },
            services => services.AddSingleton<TimeProvider>(_clock));

        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Weapons.json"), "[{ \"Id\": 110110000, \"Tier\": 1 }]");
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile), $$"""
            [
              { "Id": {{Stroke}}, "Class": "All", "Page": "Basic", "Requirement": 1 },
              { "Id": {{Smite}}, "Class": "Priest", "Page": "Style", "Style": "PriestHealer", "Requirement": 5, "Chain": "PriestSmite",
                "Cooldown": 20, "Recovery": {{Recovery}}, "Strike": { "Hit": {{SmiteHit}}, "Lifesteal": {{Lifesteal}} } },
              { "Id": {{Renew}}, "Class": "Priest", "Page": "Style", "Style": "PriestHealer", "Requirement": 5, "Chain": "PriestRenew",
                "Recovery": {{Recovery}}, "Heal": { "Percent": {{RenewPercent}}, "Duration": {{MendSeconds}} } },
              { "Id": {{GreaterRenew}}, "Class": "Priest", "Page": "Style", "Style": "PriestHealer", "Requirement": 70, "Chain": "PriestRenew",
                "Recovery": {{Recovery}}, "Heal": { "Percent": {{GreaterRenewPercent}}, "Duration": {{MendSeconds}} } },
              { "Id": {{Sanctuary}}, "Class": "Priest", "Page": "Style", "Style": "PriestHealer", "Requirement": 15, "Chain": "PriestSanctuary",
                "Recovery": {{Recovery}}, "Heal": { "Percent": {{SanctuaryPercent}}, "Duration": {{MendSeconds}}, "Shape": "Ground", "Radius": {{SanctuaryRadius}} } },
              { "Id": {{HolyGround}}, "Class": "Priest", "Page": "Style", "Style": "PriestHealer", "Requirement": 65, "Chain": "PriestSanctuary",
                "Recovery": {{Recovery}}, "Heal": { "Percent": {{HolyGroundPercent}}, "Duration": {{MendSeconds}}, "Shape": "Ground", "Radius": {{HolyGroundRadius}} } },
              { "Id": {{Prayer}}, "Class": "Priest", "Page": "Style", "Style": "PriestHealer", "Requirement": 30,
                "Recovery": {{Recovery}}, "Heal": { "Percent": {{PrayerPercent}}, "Duration": {{MendSeconds}}, "Shape": "Party", "Radius": {{PrayerRadius}} } },
              { "Id": {{Resurrection}}, "Class": "Priest", "Page": "Style", "Style": "PriestHealer", "Requirement": 45,
                "Recovery": {{Recovery}}, "Revive": {{RevivePercent}} },
              { "Id": {{VitalityPlus}}, "Class": "Priest", "Page": "Style", "Style": "PriestBattle", "Requirement": 30,
                "Buff": { "BuffType": 1, "Duration": 600, "MaxHpPct": {{VitalityPct}}, "Ally": true } },
              { "Id": {{StoneSkinPlus}}, "Class": "Priest", "Page": "Style", "Style": "PriestBattle", "Requirement": 40,
                "Buff": { "BuffType": 14, "Duration": 600, "AcPct": {{StoneSkinPct}}, "Ally": true } },
              { "Id": {{WardPlus}}, "Class": "Priest", "Page": "Style", "Style": "PriestBattle", "Requirement": 50,
                "Buff": { "BuffType": 201, "Duration": 600, "Resist": {{WardResist}}, "Ally": true } },
              { "Id": {{Frailty}}, "Class": "Priest", "Page": "Style", "Style": "PriestBattle", "Requirement": 10,
                "Curse": { "Kind": "Frailty", "Duration": 6, "Amount": {{FrailtyCut}} } },
              { "Id": {{Sunder}}, "Class": "Priest", "Page": "Style", "Style": "PriestBattle", "Requirement": 20,
                "Curse": { "Kind": "Sunder", "Duration": 6, "Amount": {{SunderCut}} } },
              { "Id": {{Hex}}, "Class": "Priest", "Page": "Style", "Style": "PriestBattle", "Requirement": 30,
                "Curse": { "Kind": "Hex", "Duration": 6, "Amount": {{HexCut}} } },
              { "Id": {{DivineShield}}, "Class": "Priest", "Page": "Mastery", "Requirement": 60,
                "Buff": { "BuffType": 205, "Duration": 8, "Shield": {{ShieldPercent}}, "Ally": true } },
              { "Id": {{GuardianAngel}}, "Class": "Priest", "Page": "Mastery", "Requirement": 70,
                "Buff": { "BuffType": 206, "Duration": 10, "Rescue": {{RescuePercent}}, "Ally": true } },
              { "Id": {{Devotion}}, "Class": "Priest", "Page": "Mastery", "Requirement": 75,
                "Buff": { "BuffType": 207, "Duration": 60, "Healing": {{DevotionBoost}}, "Party": true } },
              { "Id": {{Salvation}}, "Class": "Priest", "Page": "Mastery", "Requirement": 80,
                "Buff": { "BuffType": 208, "Duration": 5, "Guard": {{SalvationCut}}, "Party": true } }
            ]
            """);
        provider.GetRequiredService<CatalogContentFilter>().FilterItems(new Dictionary<int, ItemData>());
        return provider;
    }

    private UserSession Priest(ServiceProvider provider, int characterId, out List<Packet> sent)
    {
        var priest = Player(provider, characterId, out sent);
        priest.Class = KarusPriest;
        priest.Level = PriestLevel;
        return priest;
    }

    private UserSession Wounded(ServiceProvider provider, int characterId)
    {
        var ally = Priest(provider, characterId, out _);
        ally.MaxHp = PartyHp;
        ally.Hp = WoundedHp;
        return ally;
    }

    private static void Party(ServiceProvider provider, UserSession leader, params UserSession[] members)
    {
        var party = provider.GetRequiredService<SessionManager>().Parties.CreateParty((short)leader.CharacterId);
        leader.PartyIndex = party.Index;
        leader.IsPartyLeader = true;
        for (var index = 0; index < members.Length; index++)
        {
            party.MemberIds[index + 1] = (short)members[index].CharacterId;
            members[index].PartyIndex = party.Index;
        }
    }

    private async Task Tick(ServiceProvider provider)
    {
        _clock.Advance(TimeSpan.FromSeconds(Mending.TickSeconds));
        var expiry = new BuffExpiryService(
            provider.GetRequiredService<SessionManager>(),
            provider.GetRequiredService<IMagicExecutionService>(),
            provider.GetRequiredService<ICombatLifecycleService>(),
            provider.GetRequiredService<ICombatNotificationService>(),
            provider.GetRequiredService<ILogger<BuffExpiryService>>());
        await expiry.ProcessTickAsync(_clock.GetUtcNow().UtcTicks);
    }

    private static int[] Centre(float x, float z)
    {
        var data = new int[EffectData];
        data[CentreX] = (int)x;
        data[CentreZ] = (int)z;
        return data;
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

    private static void Hold(UserSession player, int skillId, BuffType buffType, Action<ActiveBuff> shape)
    {
        var buff = new ActiveBuff
        {
            MagicId = skillId,
            BuffType = buffType,
            ExpireTicks = DateTime.UtcNow.AddMinutes(1).Ticks,
        };
        shape(buff);
        player.ActiveBuffs[skillId] = buff;
    }

    private static void Recalculate(ServiceProvider provider, UserSession player) =>
        player.RecalculateStatsWithBuffs(provider.GetRequiredService<IGameDataService>());

    private readonly record struct LayoutRow(byte Page, byte Moral, byte Radius, int RecoveryKey, short Recovery);

    private static Dictionary<int, LayoutRow> ReadLayout(Packet layout)
    {
        layout.ResetOffset();
        layout.ReadByte();
        var rows = new Dictionary<int, LayoutRow>();
        var count = layout.ReadShort();
        for (var index = 0; index < count; index++)
        {
            var id = layout.ReadInt();
            var page = layout.ReadByte();
            layout.ReadBytes(LayoutFixedBytes - sizeof(byte) - sizeof(byte) - sizeof(byte) - sizeof(int) - sizeof(short) - sizeof(byte));
            rows[id] = new LayoutRow(page, layout.ReadByte(), layout.ReadByte(), layout.ReadInt(), layout.ReadShort());
            layout.ReadByte();
            layout.ReadString();
            layout.ReadString();
        }

        return rows;
    }

    private static bool IsPlayStyle(Packet packet, PlayStyleSubOpcode sub)
    {
        packet.ResetOffset();
        return packet.GetOpcode() == (byte)GameOpcodes.GS_PLAY_STYLE && packet.ReadByte() == (byte)sub;
    }

    private static IReadOnlyDictionary<int, MagicData> FilteredMagic(ServiceProvider provider) =>
        provider.GetRequiredService<CatalogContentFilter>().FilterMagic(AllSkills.ToDictionary(
            id => id,
            id => new MagicData { Id = id, Type1 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.Party, UseItem = 1 }));

    private static IReadOnlyDictionary<int, MagicType4Data> Buffs(ServiceProvider provider) =>
        provider.GetRequiredService<CatalogContentFilter>().FilterBuffs(new Dictionary<int, MagicType4Data>());

    private static IHealingService Healing(ServiceProvider provider) => provider.GetRequiredService<IHealingService>();

    private static IMagicStatusEffectService Status(ServiceProvider provider) =>
        provider.GetRequiredService<IMagicStatusEffectService>();

    private static IPlayStyleService Styles(ServiceProvider provider) => provider.GetRequiredService<IPlayStyleService>();
}
