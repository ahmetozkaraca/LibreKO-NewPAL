using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class PlayStylesTests
{
    private const int Defence = 1, Attack = 2;
    private const int Stroke = 101001, Slash = 101003, Hash = 105500, Defense = 101007, Scream = 106802;
    private const int Resist = 105610, Evading = 105655;
    private const int ResistLevel = 15, EvadingLevel = 55;
    private const int LegCutting = 105520, Charge = 105535;
    private const int ChargeLevel = 75;
    private const int ScreamLevel = 62;
    private const byte AttackUsable = 1 << 1;

    private static PlayStyles Warrior()
    {
        var styles = new PlayStyles();
        styles.ApplyLayout(new[]
        {
            new PlayStyles.Entry(Stroke, PlayStyles.Page.Basic, 0, 1, PlayStyles.Side.Any, Stroke),
            new PlayStyles.Entry(Defense, PlayStyles.Page.Style, Defence, 1, PlayStyles.Side.Any, Defense),
            new PlayStyles.Entry(Slash, PlayStyles.Page.Style, Attack, 1, PlayStyles.Side.Any, Slash),
            new PlayStyles.Entry(Hash, PlayStyles.Page.Style, Attack, 5, PlayStyles.Side.Any, Slash),
            new PlayStyles.Entry(Scream, PlayStyles.Page.Mastery, 0, ScreamLevel, PlayStyles.Side.Any, Scream),
        });
        return styles;
    }

    [Fact]
    public void PagesFollowBasicThenBothStylesThenMastery()
    {
        var pages = Warrior().Pages();

        Assert.Equal(new[] { "Basic", "Defence", "Attack", "Mastery" }, pages.ConvertAll(page => page.Label));
        Assert.Equal(new[] { Slash, Hash }, pages[2].SkillIds);
    }

    [Fact]
    public void ASkillWaitsOnTheCooldownTheServerNamed()
    {
        var styles = Warrior();

        Assert.Equal(Slash, styles.CooldownKey(Slash));
        Assert.Equal(Slash, styles.CooldownKey(Hash));
        Assert.Equal(Defense, styles.CooldownKey(Defense));
        Assert.Equal(LegCutting, styles.CooldownKey(LegCutting));
    }

    [Fact]
    public void ASidedPageSetsSupportLeftAndStrikesRightRowByRow()
    {
        var styles = new PlayStyles();
        styles.ApplyLayout(new[]
        {
            new PlayStyles.Entry(Slash, PlayStyles.Page.Style, Attack, 5, PlayStyles.Side.Right, Slash),
            new PlayStyles.Entry(LegCutting, PlayStyles.Page.Style, Attack, 10, PlayStyles.Side.Left, LegCutting),
            new PlayStyles.Entry(Hash, PlayStyles.Page.Style, Attack, 15, PlayStyles.Side.Right, Slash),
            new PlayStyles.Entry(Charge, PlayStyles.Page.Style, Attack, ChargeLevel, PlayStyles.Side.Left, LegCutting),
            new PlayStyles.Entry(Scream, PlayStyles.Page.Style, Attack, ChargeLevel + 1, PlayStyles.Side.Left, LegCutting),
        });

        Assert.Equal(new[] { LegCutting, Slash, Charge, Hash, Scream, PlayStyles.Gap }, styles.Pages()[0].SkillIds);
    }

    [Fact]
    public void AStyleSkillIsUsableOnlyWhileTheServerSaysSo()
    {
        var styles = Warrior();
        styles.TryGet(Hash, out var hash);
        styles.TryGet(Defense, out var defense);
        styles.TryGet(Stroke, out var stroke);

        styles.ApplyState(Attack, AttackUsable);

        Assert.True(styles.IsUsable(hash));
        Assert.False(styles.IsUsable(defense));
        Assert.True(styles.IsUsable(stroke));
    }

    [Theory]
    [InlineData(ScreamLevel - 1, true, false)]
    [InlineData(ScreamLevel, false, false)]
    [InlineData(ScreamLevel, true, true)]
    public void MasterySkillsNeedAMasterAndTheirLevel(int level, bool mastered, bool unlocked)
    {
        Warrior().TryGet(Scream, out var scream);

        Assert.Equal(unlocked, PlayStyles.IsUnlocked(scream, level, mastered));
    }

    [Fact]
    public void AStanceChangeIsReportedOnlyWhenTheActiveStyleChanges()
    {
        var styles = Warrior();

        Assert.True(styles.ApplyState(Attack, AttackUsable));
        Assert.False(styles.ApplyState(Attack, 0));
        Assert.Equal(0, styles.UsableStyles);
        Assert.True(styles.ApplyState(Defence, 0));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(6, 1)]
    [InlineData(7, 0)]
    [InlineData(0, -1)]
    public void EachClassHasTwoStyleSlots(int style, int slot)
    {
        Assert.Equal(slot, PlayStyles.SlotOf(style));
    }

    [Fact]
    public void ServerValuesReplaceTheRetailSkillText()
    {
        var skill = new SkillData.Skill { Id = Hash, Name = "Hinder", Desc = "[Passive]", Msp = 0, Recast = 0, UseItem = 379059000, NeedItem = 379059000 };

        skill.ApplyServerValues(
            new SkillData.ServerValues(4, 0, 0, 9, 30, 300, 20, 2, 100, 101007, 0, SkillTarget.Self, 0), "", "Raises your defense.");

        Assert.Equal("Hinder", skill.Name);
        Assert.Equal("Raises your defense.", skill.Desc);
        Assert.Equal(30, skill.Msp);
        Assert.Equal(300, skill.Recast);
        Assert.Equal(20, skill.Duration);
        Assert.Equal(4, skill.Type1);
        Assert.Equal(2, skill.BuffType);
        Assert.Equal(101007, skill.IconId);
        Assert.Equal(0, skill.UseItem);
        Assert.Equal(0, skill.NeedItem);
    }

    [Fact]
    public void APageListsItsSkillsByTheLevelTheyOpenAt()
    {
        var styles = new PlayStyles();
        styles.ApplyLayout(new[]
        {
            new PlayStyles.Entry(Defense, PlayStyles.Page.Style, Defence, 1, PlayStyles.Side.Any, Defense),
            new PlayStyles.Entry(Resist, PlayStyles.Page.Style, Defence, ResistLevel, PlayStyles.Side.Any, Resist),
            new PlayStyles.Entry(Evading, PlayStyles.Page.Style, Defence, EvadingLevel, PlayStyles.Side.Any, Evading),
        });

        Assert.Equal(new[] { Defense, Resist, Evading }, styles.Pages()[0].SkillIds);
    }

    [Fact]
    public void AnotherClasssCurseSlowsWithTheServersSpeedAndStaysOffThePages()
    {
        const int legCutting = 105520, slowed = 60;
        var styles = Warrior();
        var skill = new SkillData.Skill { Id = legCutting, Type1 = MagicType.Melee };
        styles.ApplyLayout(new[] { new PlayStyles.Entry(legCutting, PlayStyles.Page.Foreign, 0, 1, PlayStyles.Side.Any, legCutting) });

        skill.ApplyServerValues(new SkillData.ServerValues(
            MagicType.Buff, 0, 0, 0, 0, 0, 6, BuffKind.Speed, slowed, legCutting, 0, SkillTarget.EnemyOnly, 0), "", "");

        Assert.Equal(slowed, skill.MoveSpeedPercent);
        Assert.Empty(styles.Pages());
    }

    [Fact]
    public void AnArrowThatPinsStopsMovementAndTheServerSetsItsCastAndWeapon()
    {
        const int pinningShot = 107550, noSpeed = 0, instant = 0, anyWeapon = 9, retailCast = 13;
        var skill = new SkillData.Skill { Id = pinningShot, Type1 = MagicType.Ranged, Cast = retailCast, ItemGroup = 7 };

        skill.ApplyServerValues(new SkillData.ServerValues(
            MagicType.Ranged, MagicType.Buff, instant, anyWeapon, 0, 0, 2, BuffKind.Freeze, noSpeed, pinningShot, 0,
            SkillTarget.EnemyOnly, 0), "Pinning Shot", "");

        Assert.True(skill.CursesOnHit);
        Assert.Equal(BuffKind.StoppedPercent, skill.MoveSpeedPercent);
        Assert.Equal(instant, skill.Cast);
        Assert.Equal(anyWeapon, skill.ItemGroup);
    }

    [Theory]
    [InlineData(6, true)]
    [InlineData(1, false)]
    public void OnlyAPoisonRidingOnAHitCountsAsPoison(int attribute, bool poisons)
    {
        var skill = new SkillData.Skill { Type1 = MagicType.Ranged, Type2 = MagicType.DotHeal, Attribute = attribute };

        Assert.Equal(poisons, skill.PoisonsOnHit);
    }

    [Theory]
    [InlineData(PlayStyles.Stance.Dagger, PlayStyles.StanceNeed.Dagger, true)]
    [InlineData(PlayStyles.Stance.Bow, PlayStyles.StanceNeed.Dagger, false)]
    [InlineData(PlayStyles.Stance.Bow, PlayStyles.StanceNeed.Bow, true)]
    [InlineData(PlayStyles.Stance.Dagger | PlayStyles.Stance.Shield, PlayStyles.StanceNeed.Shield, true)]
    [InlineData(PlayStyles.Stance.Dagger, PlayStyles.StanceNeed.Shield, false)]
    [InlineData(PlayStyles.Stance.None, PlayStyles.StanceNeed.Any, true)]
    public void ASkillWaitsForTheStanceItNeeds(PlayStyles.Stance held, PlayStyles.StanceNeed need, bool usable)
    {
        const int assassin = 3, bothRogueStyles = 0b11, stab = 102005;
        var styles = new PlayStyles();
        styles.ApplyLayout(new[] { new PlayStyles.Entry(stab, PlayStyles.Page.Style, assassin, 1, PlayStyles.Side.Right, stab, need) });

        styles.ApplyState(assassin, bothRogueStyles, held);

        Assert.True(styles.TryGet(stab, out var entry));
        Assert.Equal(usable, styles.IsUsable(entry));
    }

    [Fact]
    public void TheRoguesSecondPageIsUtilityAndOpeningsAreCounted()
    {
        const int utility = 4;
        Assert.Equal("Utility", PlayStyles.StyleName(utility));
        Assert.Equal("Opening", PlayStyles.OpeningText(1));
        Assert.Equal("Opening x3", PlayStyles.OpeningText(3));
    }

    [Fact]
    public void TheServerTurnsARetailHealIntoAGroundCircle()
    {
        const int sanctuary = 112570, radius = 5, retailRadius = 20, cast = 15, anyWeapon = 9, msp = 30, recast = 150;
        const int seconds = 10, neutralSpeed = 100, icon = 901205, reach = 25;
        var skill = new SkillData.Skill
        {
            Id = sanctuary, Type1 = MagicType.DotHeal, Moral = SkillTarget.PartyAll, Radius = retailRadius, Cast = cast,
        };

        skill.ApplyServerValues(new SkillData.ServerValues(
            MagicType.DotHeal, 0, cast, anyWeapon, msp, recast, seconds, 0, neutralSpeed, icon, reach,
            SkillTarget.AreaFriend, radius), "Sanctuary", "");

        Assert.True(skill.IsGroundArea);
        Assert.False(skill.IsEnemy);
        Assert.Equal(radius, skill.Radius);
    }

    [Fact]
    public void ThePriestPagesAreHealingAndBlessing()
    {
        const int healing = 7, blessing = 8;
        Assert.Equal("Healing", PlayStyles.StyleName(healing));
        Assert.Equal("Blessing", PlayStyles.StyleName(blessing));
    }

    [Fact]
    public void APriestSkillCarriesTheClassWideLock()
    {
        const int smite = 111511, renew = 111503, healing = 7, lockKey = -1004, tenths = 10;
        var styles = new PlayStyles();
        styles.ApplyLayout(new[]
        {
            new PlayStyles.Entry(Stroke, PlayStyles.Page.Basic, 0, 1, PlayStyles.Side.Any, Stroke),
            new PlayStyles.Entry(smite, PlayStyles.Page.Style, healing, 5, PlayStyles.Side.Left, smite, PlayStyles.StanceNeed.Any, lockKey, tenths),
            new PlayStyles.Entry(renew, PlayStyles.Page.Style, healing, 5, PlayStyles.Side.Right, renew, PlayStyles.StanceNeed.Any, lockKey, tenths),
        });

        Assert.Equal(new PlayStyles.Lock(lockKey, 1.0), styles.RecoveryOf(smite));
        Assert.Equal(styles.RecoveryOf(smite), styles.RecoveryOf(renew));
        Assert.Null(styles.RecoveryOf(Stroke));
    }

    [Fact]
    public void ThePriestCurseKindsMatchTheServerBuffTypes()
    {
        Assert.Equal(202, BuffKind.Frailty);
        Assert.Equal(203, BuffKind.Sunder);
        Assert.Equal(204, BuffKind.Hex);
    }

    [Fact]
    public void TheMagePagesAreFireAndMagic()
    {
        const int fire = 5, magic = 6;
        Assert.Equal("Fire", PlayStyles.StyleName(fire));
        Assert.Equal("Magic", PlayStyles.StyleName(magic));
    }

    [Theory]
    [InlineData(1, FlameBolt)]
    [InlineData(39, FlameBolt)]
    [InlineData(40, FlameBoltPlus)]
    [InlineData(80, BlazingBolt)]
    public void TheBasicAttackCastsTheHighestOpenRankOfTheAutoSpell(int level, int expected)
    {
        Assert.Equal(expected, Mage().AutoSkill(level));
    }

    [Fact]
    public void AClassWithoutAnAutoSpellKeepsItsWeaponSwing()
    {
        Assert.Equal(PlayStyles.NoSkill, Warrior().AutoSkill(80));
    }

    [Fact]
    public void IceBlockHoldsTheMageInPlace()
    {
        Assert.Equal(BuffKind.StoppedPercent, BuffKind.MoveSpeedPercent(MagicType.Buff, BuffKind.Encased, null));
        Assert.Equal(209, BuffKind.Encased);
        Assert.Equal(23, BuffKind.InstantMagic);
    }

    private const int FlameBolt = 109518, FlameBoltPlus = 110518, BlazingBolt = 110515, Burn = 109503;

    private static PlayStyles Mage()
    {
        const int fire = 5;
        var styles = new PlayStyles();
        styles.ApplyLayout(new[]
        {
            new PlayStyles.Entry(FlameBolt, PlayStyles.Page.Style, fire, 1, PlayStyles.Side.Left, FlameBolt, Auto: true),
            new PlayStyles.Entry(FlameBoltPlus, PlayStyles.Page.Style, fire, 40, PlayStyles.Side.Left, FlameBolt, Auto: true),
            new PlayStyles.Entry(BlazingBolt, PlayStyles.Page.Style, fire, 70, PlayStyles.Side.Left, FlameBolt, Auto: true),
            new PlayStyles.Entry(Burn, PlayStyles.Page.Style, fire, 5, PlayStyles.Side.Left, Burn),
        });
        return styles;
    }

    [Fact]
    public void AStunStopsMovement()
    {
        Assert.Equal(BuffKind.StoppedPercent, BuffKind.MoveSpeedPercent(MagicType.Buff, BuffKind.Stun, 0));
    }

    [Theory]
    [InlineData(105, true, 106)]
    [InlineData(101, true, 106)]
    [InlineData(106, false, 105)]
    [InlineData(208, false, 207)]
    [InlineData(211, true, 212)]
    public void TheGmMasterSwitchStaysInTheClassFamily(int classCode, bool master, int expected)
    {
        Assert.Equal(expected, CharacterClassCatalog.WithMastery(classCode, master));
    }
}
