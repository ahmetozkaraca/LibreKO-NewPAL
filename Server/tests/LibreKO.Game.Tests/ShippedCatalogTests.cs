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

    private sealed class CatalogRemap(ContentCatalog catalog) : LibreKO.Common.Domain.Services.IItemRemap
    {
        public int Resolve(int itemId) => catalog.Resolve(itemId);

        public bool IsRetired(int itemId) => catalog.IsRetired(itemId);
    }

    private static string CatalogFolder([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "LibreKO.Game", "Seed", "Catalog"));
}
