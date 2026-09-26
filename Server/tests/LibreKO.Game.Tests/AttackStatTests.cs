using FluentAssertions;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class AttackStatTests
{
    private const int WeaponId = 4242;
    private const short WeaponDamage = 100;
    private const byte Level = 60;
    private const byte Low = 50;
    private const byte High = 150;
    private const byte Other = 60;
    private const int DefenceTreeSlot = 6;
    private const byte DefenceTreePoints = 40;
    private const int SkillTreeSlots = 9;

    [Theory]
    [InlineData((short)102)]
    [InlineData((short)107)]
    [InlineData((short)108)]
    [InlineData((short)202)]
    [InlineData((short)208)]
    public void ARogueTakesItsAttackFromDexterity(short classId)
    {
        var fromDexterity = TotalHit(classId, strength: Low, dexterity: High);
        var fromStrength = TotalHit(classId, strength: High, dexterity: Low);

        fromDexterity.Should().BeGreaterThan(fromStrength);
    }

    [Theory]
    [InlineData((short)101)]
    [InlineData((short)106)]
    [InlineData((short)201)]
    [InlineData((short)205)]
    [InlineData((short)104)]
    public void EveryOtherClassTakesItsRetailAttackFromStrength(short classId)
    {
        var fromStrength = TotalHit(classId, strength: High, dexterity: Low);
        var fromDexterity = TotalHit(classId, strength: Low, dexterity: High);

        fromStrength.Should().BeGreaterThan(fromDexterity);
    }

    [Theory]
    [InlineData((short)104)]
    [InlineData((short)112)]
    [InlineData((short)211)]
    public void APriestSetToIntelligenceTakesItsAttackFromIt(short classId)
    {
        var fromIntelligence = Calculate(classId, Low, Low, skillPoints: null, AttackStat.Intelligence, intelligence: High).TotalHit;
        var fromStrength = Calculate(classId, High, Low, skillPoints: null, AttackStat.Intelligence, intelligence: Low).TotalHit;

        fromIntelligence.Should().BeGreaterThan(fromStrength);
    }

    [Theory]
    [InlineData((short)201, true)]
    [InlineData((short)106, true)]
    [InlineData((short)103, false)]
    [InlineData((short)104, false)]
    public void OnlyWarriorsDrawOnTheDefenceTree(short classId, bool draws)
    {
        var points = new byte[SkillTreeSlots];
        points[DefenceTreeSlot] = DefenceTreePoints;

        var stats = Calculate(classId, Other, Other, points);

        (stats.ResistanceBonus > 0).Should().Be(draws);
    }

    private static ushort TotalHit(short classId, byte strength, byte dexterity) =>
        Calculate(classId, strength, dexterity, skillPoints: null).TotalHit;

    private static DerivedStats Calculate(
        short classId, byte strength, byte dexterity, byte[]? skillPoints,
        AttackStat attackStat = AttackStat.Retail, byte intelligence = Other)
    {
        var gameData = Substitute.For<IGameDataService>();
        gameData.GetItem(WeaponId).Returns(new ItemData { Num = WeaponId, Kind = (byte)ItemKind.SwordOneHand, Damage = WeaponDamage });
        var inventory = new ItemSlot[InventoryConstants.InventoryTotal];
        for (var slot = 0; slot < inventory.Length; slot++)
            inventory[slot] = new ItemSlot();
        inventory[InventoryConstants.RightHand].ItemId = WeaponId;
        inventory[InventoryConstants.RightHand].Count = 1;
        var coefficient = new CoefficientData
        {
            ClassId = classId, Sword = 0.0003, Ac = 1, Hitrate = 1, Evasionrate = 1, AttackStat = attackStat,
        };

        return AbilityCalculator.Calculate(
            Level, strength, Other, dexterity, intelligence, classId, coefficient, inventory, gameData, skillPoints);
    }
}
