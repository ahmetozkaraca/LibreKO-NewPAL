using System.Runtime.CompilerServices;
using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Game.Catalog;
using LibreKO.Game.World;

namespace LibreKO.Game.Tests;

public class ShippedCatalogTests
{
    private const byte FirstTier = 1;
    private const byte TopTier = 6;
    private const int Raptor = 156210000;
    private const int IronImpact = 146210000;
    private const int LongSword = 120310000;
    private const short Warrior = 101;
    private const short Rogue = 102;
    private const short Priest = 104;

    private const short PriestRecovery = 10;
    private const byte LateLevel = 70;
    private const short EarlyHitCap = 200;
    private const short TopHitCap = 240;
    private const short TrueDamageCap = 300;
    private const short StrongestMend = 35;
    private const string CurseLock = "PriestCurse";
    private const string EmergencyLock = "PriestEmergency";
    private const short MageTopHit = 300;
    private const short StrongestFieldTick = 12;
    private const string FireFieldLock = "MageFire";
    private const int CloseFamilies = 3;
    private const byte FirstLevel = 1;

    private static readonly int[] BasicSkills = [101001, 101002, 107705, 109015, 491353];

    internal static readonly ContentCatalog Catalog = ContentCatalog.Load(CatalogFolder());

    [Theory]
    [InlineData((short)101)]
    [InlineData((short)102)]
    [InlineData((short)103)]
    [InlineData((short)104)]
    [InlineData((short)201)]
    [InlineData((short)202)]
    [InlineData((short)203)]
    [InlineData((short)204)]
    public void EveryClassStartsWithAWeaponItCanTrainWith(short classId)
    {
        var slots = new ItemSlot[InventoryConstants.InventoryTotal];
        for (var index = 0; index < slots.Length; index++)
            slots[index] = new ItemSlot();
        UserSessionBinaryState.LoadSlots(
            slots, StarterCharacterLoadout.CreateInitialItems(classId, new CatalogRemap(Catalog)));

        var starter = slots.Single(slot => !slot.IsEmpty).ItemId;

        Catalog.ItemIds.Should().Contain(starter);
        Catalog.StyleOf(starter).BelongsTo(classId).Should().BeTrue();
        Catalog.TierOf(starter).Should().Be(FirstTier);
    }

    [Fact]
    public void EveryStyleHasAWeaponAtTheFirstTier()
    {
        foreach (var style in Enum.GetValues<WeaponStyle>().Where(style => style != WeaponStyle.None && style.GateOf() == StyleGate.Wielded))
        {
            Catalog.WeaponStyles
                .Where(pair => pair.Value == style)
                .Should().Contain(pair => Catalog.TierOf(pair.Key) == FirstTier, $"{style} needs a starting weapon");
        }
    }

    [Fact]
    public void TheBasicPageHoldsOnlyTheSharedCombatAndTravelSkills()
    {
        Catalog.Skills.Values
            .Where(skill => skill.Page == CatalogSkillPage.Basic)
            .Select(skill => skill.Id)
            .Should().BeEquivalentTo(BasicSkills);
    }

    [Fact]
    public void TheRaptorIsATopTierWarriorWeapon()
    {
        Catalog.StyleFor(Raptor, Warrior).Should().Be(WeaponStyle.WarriorAttack);
        Catalog.StyleFor(Raptor, Priest).Should().Be(WeaponStyle.None);
        Catalog.TierOf(Raptor).Should().Be(TopTier);
    }

    [Fact]
    public void ClubsServeWarriorsAndPriestsInTheirOwnStyles()
    {
        Catalog.StyleFor(IronImpact, Warrior).Should().Be(WeaponStyle.WarriorAttack);
        Catalog.StyleFor(IronImpact, Priest).Should().Be(WeaponStyle.PriestBattle);
        Catalog.StyleFor(IronImpact, Rogue).Should().Be(WeaponStyle.None);
    }

    [Fact]
    public void LongSwordsStayWithWarriors()
    {
        Catalog.StyleFor(LongSword, Warrior).Should().Be(WeaponStyle.WarriorDefence);
        Catalog.StyleFor(LongSword, Priest).Should().Be(WeaponStyle.None);
    }

    [Fact]
    public void ThePriestKitHoldsItsOwnLimits()
    {
        var priest = Catalog.Skills.Values.Where(skill => skill.Class == CatalogClass.Priest).ToList();

        priest.Should().OnlyContain(skill => skill.Recovery == PriestRecovery, "every priest skill holds the others back a second");
        priest.Where(skill => skill.Strike != null).Should().OnlyContain(skill =>
            skill.Strike!.Hit <= (skill.Requirement < LateLevel ? EarlyHitCap : TopHitCap)
            && skill.Strike.TrueDamage <= TrueDamageCap);
        priest.Where(skill => skill.Heal != null).Should().OnlyContain(skill => skill.Heal!.Percent <= StrongestMend);
        priest.Where(skill => skill.Curse != null).Should().OnlyContain(skill => skill.CooldownGroup == CurseLock);
        priest.Where(skill => skill.Buff is { Rescue: not null } or { Guard: not null })
            .Should().HaveCount(2).And.OnlyContain(skill => skill.CooldownGroup == EmergencyLock);
        priest.Should().OnlyContain(skill => File.Exists(IconFile(skill.Icon!.Value)), "every priest skill has its own icon");
    }

    [Fact]
    public void TheMageKitHoldsItsOwnLimits()
    {
        var mage = Catalog.Skills.Values.Where(skill => skill.Class == CatalogClass.Mage).ToList();

        mage.Where(skill => skill.Spell is { Far: false }).Should().OnlyContain(skill =>
            skill.Spell!.Hit <= (skill.Requirement < LateLevel ? EarlyHitCap : MageTopHit));
        mage.Where(skill => skill.Spell is { Far: true }).Should().OnlyContain(
            skill => skill.Spell!.Hit <= MageTopHit, "a far spell is written at its close strength and scaled down by the setting");
        mage.Where(skill => skill.Style == WeaponStyle.MageArcane).Should().OnlyContain(
            skill => skill.Spell == null && skill.Field == null || skill.Field!.Curse != null, "the magic page deals no damage");
        mage.Where(skill => skill.Field is { Burns: true }).Should().OnlyContain(skill =>
            skill.Field!.Tick <= StrongestFieldTick && skill.CooldownGroup == FireFieldLock);
        mage.Where(skill => skill.Auto).Select(skill => skill.Chain).Distinct().Should().ContainSingle();
        mage.Should().Contain(skill => skill.Auto && skill.Requirement <= FirstLevel, "a new mage can attack from the start");
        mage.Where(skill => skill.Spell is { Far: false }).Select(skill => skill.Chain).Distinct()
            .Should().HaveCount(CloseFamilies, "close damage rotates between three families");
        mage.Should().OnlyContain(skill => File.Exists(IconFile(skill.Icon!.Value)), "every mage skill has its own icon");
    }

    private sealed class CatalogRemap(ContentCatalog catalog) : LibreKO.Common.Domain.Services.IItemRemap
    {
        public int Resolve(int itemId) => catalog.Resolve(itemId);

        public bool IsRetired(int itemId) => catalog.IsRetired(itemId);
    }

    private static string IconFile(int icon, [CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(
            Path.GetDirectoryName(thisFile)!, "..", "..", "..", "Client", "assets", "ui", "icons", "skills", $"{icon}.png"));

    private static string CatalogFolder([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "LibreKO.Game", "Seed", "Catalog"));
}
