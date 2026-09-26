using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Common.Tests;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class WeaponRulesTests : EconomyTestBase, IDisposable
{
    private const int OneHandSword = 120010000;
    private const int TwoHandSword = 125010000;
    private const int KiteShield = 170110000;
    private const int Dagger = 110010000;
    private const int Bow = 160010000;
    private const int Mace = 190410000;
    private const int Club = 145310000;
    private const int Spear = 156210000;
    private const int MithrilSword = 126410000;
    private const int RoguePauldron = 247001000;

    private const byte SlotEitherHand = 0;
    private const byte SlotLeftHandOnly = 2;
    private const byte SlotTwoHandRight = 3;
    private const byte SlotTwoHandLeft = 4;
    private const byte SlotPauldron = 5;
    private const short ShieldArmour = 50;
    private const short ShieldDurability = 5000;
    private const short HeavyStrength = 250;
    private const byte LowStrength = 50;
    private const byte TopTier = 6;
    private const byte FirstTier = 1;
    private const byte BelowTopTierLevel = 60;
    private const byte TopTierLevel = 65;
    private const int CastingSkill = 105505;

    private const short KarusWarrior = 101;
    private const short KarusRogue = 102;
    private const short KarusMage = 103;
    private const short KarusPriest = 104;

    private const byte MoveRequest = 1;
    private const byte ToggleShieldRequest = 4;
    private const byte ShieldPosition = 0;
    private const int SwapCooldownSeconds = 3;

    private readonly string _catalogRoot = Path.Combine(Path.GetTempPath(), "libreko-weapons-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new();

    public void Dispose()
    {
        if (Directory.Exists(_catalogRoot))
            Directory.Delete(_catalogRoot, recursive: true);
    }

    [Fact]
    public async Task WithTheRulesOffATwoHandedWeaponStillNeedsAnEmptyLeftHand()
    {
        using var provider = Provider(rulesOn: false);
        var warrior = Wielding(provider, 9301, KarusWarrior, left: KiteShield);
        Give(warrior, 0, TwoHandSword);

        await Equip(provider, warrior, TwoHandSword, InventoryConstants.RightHand);

        warrior.Inventory[InventoryConstants.RightHand].IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData(KarusWarrior, OneHandSword, true)]
    [InlineData(KarusWarrior, TwoHandSword, true)]
    [InlineData(KarusWarrior, Club, true)]
    [InlineData(KarusWarrior, Spear, true)]
    [InlineData(KarusWarrior, Mace, false)]
    [InlineData(KarusPriest, Club, true)]
    [InlineData(KarusPriest, Mace, true)]
    [InlineData(KarusPriest, OneHandSword, false)]
    [InlineData(KarusPriest, Spear, false)]
    [InlineData(KarusRogue, Bow, true)]
    [InlineData(KarusRogue, Club, false)]
    [InlineData(KarusMage, Dagger, false)]
    [InlineData(KarusWarrior, KiteShield, false)]
    public async Task TheMainHandTakesTheClassesWeapons(short classId, int itemId, bool equipped)
    {
        using var provider = Provider(rulesOn: true);
        var player = Wielding(provider, 9302, classId);
        Give(player, 0, itemId);

        await Equip(provider, player, itemId, InventoryConstants.RightHand);

        (player.Inventory[InventoryConstants.RightHand].ItemId == itemId).Should().Be(equipped);
    }

    [Theory]
    [InlineData(KarusWarrior, OneHandSword, true)]
    [InlineData(KarusWarrior, TwoHandSword, false)]
    [InlineData(KarusWarrior, KiteShield, false)]
    [InlineData(KarusPriest, Mace, true)]
    [InlineData(KarusPriest, Club, false)]
    [InlineData(KarusRogue, Dagger, true)]
    [InlineData(KarusRogue, Bow, false)]
    [InlineData(KarusMage, Dagger, false)]
    public async Task TheOffHandTakesOnlyTheClassesOneHandedWeapon(short classId, int itemId, bool equipped)
    {
        using var provider = Provider(rulesOn: true);
        var player = Wielding(provider, 9303, classId);
        Give(player, 0, itemId);

        await Equip(provider, player, itemId, InventoryConstants.LeftHand);

        (player.Inventory[InventoryConstants.LeftHand].ItemId == itemId).Should().Be(equipped);
    }

    [Theory]
    [InlineData(KarusWarrior)]
    [InlineData(KarusRogue)]
    [InlineData(KarusMage)]
    [InlineData(KarusPriest)]
    public async Task EveryClassCanStrapAShieldIntoTheShieldSlot(short classId)
    {
        using var provider = Provider(rulesOn: true);
        var player = Wielding(provider, 9304, classId);
        Give(player, 0, KiteShield);

        await StrapShield(provider, player);

        player.Inventory[InventoryConstants.ShieldSlot].ItemId.Should().Be(KiteShield);
    }

    [Fact]
    public async Task OnlyAShieldFitsTheShieldSlot()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9305, KarusWarrior);
        Give(warrior, 0, OneHandSword);

        await Move(provider, warrior, ItemMoveDirection.InventoryToShieldSlot, OneHandSword, 0, ShieldPosition);

        warrior.Inventory[InventoryConstants.ShieldSlot].IsEmpty.Should().BeTrue();
        Bag(warrior, 0).ItemId.Should().Be(OneHandSword);
    }

    [Fact]
    public async Task ATwoHandedWeaponLeavesTheOffHandWeaponInPlaceButIdle()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9306, KarusWarrior, left: OneHandSword);
        Give(warrior, 0, TwoHandSword);

        await Equip(provider, warrior, TwoHandSword, InventoryConstants.RightHand);

        warrior.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(TwoHandSword);
        warrior.Inventory[InventoryConstants.LeftHand].ItemId.Should().Be(OneHandSword);
        warrior.GetEquippedItem(InventoryConstants.RightHand).ItemId.Should().Be(TwoHandSword);
        warrior.GetEquippedItem(InventoryConstants.LeftHand).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task ABowInTheMainHandIsHeldInTheLeftHandAndIdlesTheDagger()
    {
        using var provider = Provider(rulesOn: true);
        var rogue = Wielding(provider, 9307, KarusRogue, left: Dagger);
        Give(rogue, 0, Bow);

        await Equip(provider, rogue, Bow, InventoryConstants.RightHand);

        rogue.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(Bow);
        rogue.Inventory[InventoryConstants.LeftHand].ItemId.Should().Be(Dagger);
        rogue.GetEquippedItem(InventoryConstants.RightHand).IsEmpty.Should().BeTrue();
        rogue.GetEquippedItem(InventoryConstants.LeftHand).ItemId.Should().Be(Bow);
        CombatReach.RangedWeapon(rogue, GameData(provider))!.Num.Should().Be(Bow);
    }

    [Fact]
    public async Task AStrappedShieldGivesNothingUntilItIsRaised()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9308, KarusWarrior, right: TwoHandSword, left: OneHandSword, out var sent);
        Recalculate(provider, warrior);
        var bareArmour = warrior.Stats.TotalAc;
        Give(warrior, 0, KiteShield, durability: ShieldDurability);

        await StrapShield(provider, warrior);

        warrior.Stats.TotalAc.Should().Be(bareArmour, "a lowered shield adds no armour");
        warrior.GetEquippedItem(InventoryConstants.LeftHand).IsEmpty.Should().BeTrue();

        await ToggleShield(provider, warrior);

        LastStance(sent).Should().Be(ShieldStanceResult.Changed);
        warrior.ShieldRaised.Should().BeTrue();
        warrior.Stats.TotalAc.Should().Be((short)(bareArmour + ShieldArmour));
        warrior.GetEquippedItem(InventoryConstants.RightHand).ItemId.Should().Be(OneHandSword);
        warrior.GetEquippedItem(InventoryConstants.LeftHand).ItemId.Should().Be(KiteShield);
        warrior.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(TwoHandSword, "raising a shield moves nothing");

        _clock.Advance(TimeSpan.FromSeconds(SwapCooldownSeconds));
        await ToggleShield(provider, warrior);

        warrior.ShieldRaised.Should().BeFalse();
        warrior.Stats.TotalAc.Should().Be(bareArmour);
        warrior.GetEquippedItem(InventoryConstants.RightHand).ItemId.Should().Be(TwoHandSword);
    }

    [Fact]
    public async Task TheStyleFollowsTheWeaponInUse()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9309, KarusWarrior, right: Club, left: OneHandSword);
        Give(warrior, 0, KiteShield);
        await StrapShield(provider, warrior);
        var playStyles = provider.GetRequiredService<IPlayStyleService>();

        playStyles.ActiveStyle(warrior).Should().Be(WeaponStyle.WarriorAttack);

        await ToggleShield(provider, warrior);

        playStyles.ActiveStyle(warrior).Should().Be(WeaponStyle.WarriorDefence);
    }

    [Fact]
    public async Task AClubTrainsTheWarriorAndLeavesEveryPriestPageOpen()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9310, KarusWarrior, right: Club);
        var priest = Wielding(provider, 9311, KarusPriest, right: Club);
        Recalculate(provider, warrior);
        Recalculate(provider, priest);
        var playStyles = provider.GetRequiredService<IPlayStyleService>();

        playStyles.ActiveStyle(warrior).Should().Be(WeaponStyle.WarriorAttack);
        playStyles.ActiveStyle(priest).Should().Be(WeaponStyle.None, "no priest page follows the weapon");
        playStyles.IsUsable(priest, WeaponStyle.PriestHealer).Should().BeTrue();
        playStyles.IsUsable(priest, WeaponStyle.PriestBattle).Should().BeTrue();
    }

    [Fact]
    public async Task RaisingWithoutAShieldIsRefusedWithAReply()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9312, KarusWarrior, right: OneHandSword, out var sent);

        await ToggleShield(provider, warrior);

        warrior.ShieldRaised.Should().BeFalse();
        LastStance(sent).Should().Be(ShieldStanceResult.Refused);
    }

    [Fact]
    public async Task ASecondToggleInsideTheCooldownIsRefusedWithAReply()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9313, KarusWarrior, right: OneHandSword, out var sent);
        Give(warrior, 0, KiteShield);
        await StrapShield(provider, warrior);
        await ToggleShield(provider, warrior);

        _clock.Advance(TimeSpan.FromSeconds(SwapCooldownSeconds - 1));
        await ToggleShield(provider, warrior);

        warrior.ShieldRaised.Should().BeTrue();
        LastStance(sent).Should().Be(ShieldStanceResult.CoolingDown);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await ToggleShield(provider, warrior);

        warrior.ShieldRaised.Should().BeFalse();
    }

    [Fact]
    public async Task AToggleWhileCastingIsRefusedWithAReply()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9314, KarusWarrior, right: OneHandSword, out var sent);
        Give(warrior, 0, KiteShield);
        await StrapShield(provider, warrior);
        warrior.CastingSkillId = CastingSkill;

        await ToggleShield(provider, warrior);

        warrior.ShieldRaised.Should().BeFalse();
        LastStance(sent).Should().Be(ShieldStanceResult.Busy);
    }

    [Fact]
    public async Task WithTheRulesOffAToggleIsAnsweredAsDisabled()
    {
        using var provider = Provider(rulesOn: false);
        var warrior = Wielding(provider, 9315, KarusWarrior, right: OneHandSword, out var sent);

        await ToggleShield(provider, warrior);

        LastStance(sent).Should().Be(ShieldStanceResult.Disabled);
    }

    [Fact]
    public async Task TakingTheRaisedShieldOffLowersIt()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9316, KarusWarrior, right: OneHandSword, out var sent);
        Recalculate(provider, warrior);
        var bareArmour = warrior.Stats.TotalAc;
        Give(warrior, 0, KiteShield);
        await StrapShield(provider, warrior);
        await ToggleShield(provider, warrior);

        await Move(provider, warrior, ItemMoveDirection.ShieldSlotToInventory, KiteShield, ShieldPosition, 0);

        Bag(warrior, 0).ItemId.Should().Be(KiteShield);
        warrior.ShieldRaised.Should().BeFalse();
        warrior.Stats.TotalAc.Should().Be(bareArmour);
        warrior.GetEquippedItem(InventoryConstants.RightHand).ItemId.Should().Be(OneHandSword);
        LastStance(sent).Should().Be(ShieldStanceResult.State);
    }

    [Fact]
    public async Task WeaponsNeedNoStatsWhileArmourStillDoes()
    {
        using var provider = Provider(rulesOn: true);
        var rogue = Wielding(provider, 9317, KarusRogue);
        rogue.Strength = LowStrength;
        Give(rogue, 0, Dagger);
        Give(rogue, 1, RoguePauldron);

        await Equip(provider, rogue, Dagger, InventoryConstants.RightHand);
        await Move(provider, rogue, ItemMoveDirection.InventoryToSlot, RoguePauldron, 1, InventoryConstants.Breast);

        rogue.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(Dagger);
        rogue.Inventory[InventoryConstants.Breast].IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData(BelowTopTierLevel, false)]
    [InlineData(TopTierLevel, true)]
    public async Task ACatalogWeaponNeedsTheLevelOfItsTier(byte level, bool equipped)
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9318, KarusWarrior);
        warrior.Level = level;
        Give(warrior, 0, MithrilSword);

        await Equip(provider, warrior, MithrilSword, InventoryConstants.RightHand);

        (warrior.Inventory[InventoryConstants.RightHand].ItemId == MithrilSword).Should().Be(equipped);
    }

    private ServiceProvider Provider(bool rulesOn)
    {
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.GetCoefficient(Arg.Any<short>()).Returns(CreateBasicCoefficient(KarusWarrior));
                gameData.GetItem(OneHandSword).Returns(Weapon(OneHandSword, SlotEitherHand, ItemKind.SwordOneHand));
                gameData.GetItem(TwoHandSword).Returns(Weapon(TwoHandSword, SlotTwoHandRight, ItemKind.SwordTwoHand));
                gameData.GetItem(MithrilSword).Returns(Weapon(MithrilSword, SlotTwoHandRight, ItemKind.SwordTwoHand));
                gameData.GetItem(Dagger).Returns(Weapon(Dagger, SlotEitherHand, ItemKind.Dagger));
                gameData.GetItem(Bow).Returns(Weapon(Bow, SlotTwoHandLeft, ItemKind.Bow));
                gameData.GetItem(Mace).Returns(Weapon(Mace, SlotEitherHand, ItemKind.ClubOneHand));
                gameData.GetItem(Club).Returns(Weapon(Club, SlotTwoHandRight, ItemKind.ClubTwoHand));
                gameData.GetItem(Spear).Returns(Weapon(Spear, SlotTwoHandRight, ItemKind.SpearTwoHand));
                gameData.GetItem(KiteShield).Returns(new ItemData
                {
                    Num = KiteShield, Slot = SlotLeftHandOnly, Kind = (byte)ItemKind.Shield, Ac = ShieldArmour,
                });
                gameData.GetItem(RoguePauldron).Returns(new ItemData
                {
                    Num = RoguePauldron, Slot = SlotPauldron, Kind = (byte)ItemKind.ArmourRogue, ReqStr = HeavyStrength,
                });
            },
            settings =>
            {
                settings.WeaponRules.Enabled = rulesOn;
                settings.WeaponRules.SwapCooldownSeconds = SwapCooldownSeconds;
                settings.Catalog.Enabled = true;
                settings.Catalog.Directory = _catalogRoot;
            },
            services => services.AddSingleton<TimeProvider>(_clock));

        WriteCatalog();
        provider.GetRequiredService<CatalogContentFilter>().FilterItems(new Dictionary<int, ItemData>());
        return provider;
    }

    private void WriteCatalog()
    {
        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Weapons.json"), $$"""
            [
              { "Id": {{OneHandSword}}, "Style": "WarriorDefence", "Tier": {{FirstTier}} },
              { "Id": {{TwoHandSword}}, "Style": "WarriorAttack", "Tier": {{FirstTier}} },
              { "Id": {{MithrilSword}}, "Style": "WarriorAttack", "Tier": {{TopTier}} },
              { "Id": {{Spear}}, "Style": "WarriorAttack", "Tier": {{FirstTier}} },
              { "Id": {{Dagger}}, "Style": "RogueAssassin", "Tier": {{FirstTier}} },
              { "Id": {{Bow}}, "Style": "RogueAssassin", "Tier": {{FirstTier}} },
              { "Id": {{Mace}}, "Style": "PriestHealer", "Tier": {{FirstTier}} },
              { "Id": {{Club}}, "Style": "PriestBattle", "SharedStyle": "WarriorAttack", "Tier": {{FirstTier}} },
              { "Id": {{KiteShield}}, "Tier": {{FirstTier}} }
            ]
            """);
    }

    private static ItemData Weapon(int itemId, byte slot, ItemKind kind) =>
        new() { Num = itemId, Slot = slot, Kind = (byte)kind, ReqStr = HeavyStrength };

    private static IGameDataService GameData(ServiceProvider provider) =>
        provider.GetRequiredService<IGameDataService>();

    private static void Recalculate(ServiceProvider provider, UserSession player)
    {
        var gameData = GameData(provider);
        player.RecalculateStats(gameData.GetCoefficient(player.Class)!, gameData);
    }

    private static UserSession Wielding(ServiceProvider provider, int characterId, short classId, int right = 0, int left = 0) =>
        Wielding(provider, characterId, classId, right, left, out _);

    private static UserSession Wielding(
        ServiceProvider provider, int characterId, short classId, int right, out List<Packet> sent) =>
        Wielding(provider, characterId, classId, right, 0, out sent);

    private static UserSession Wielding(
        ServiceProvider provider, int characterId, short classId, int right, int left, out List<Packet> sent)
    {
        var player = Player(provider, characterId, out sent);
        player.Class = classId;
        player.Level = TopTierLevel;
        player.Strength = LowStrength;
        Hold(player, InventoryConstants.RightHand, right);
        Hold(player, InventoryConstants.LeftHand, left);
        return player;
    }

    private static void Hold(UserSession player, int slot, int itemId)
    {
        if (itemId == 0)
            return;

        player.Inventory[slot].ItemId = itemId;
        player.Inventory[slot].Count = 1;
    }

    private static Task Equip(ServiceProvider provider, UserSession player, int itemId, int slot) =>
        Move(provider, player, ItemMoveDirection.InventoryToSlot, itemId, 0, slot);

    private static Task StrapShield(ServiceProvider provider, UserSession player) =>
        Move(provider, player, ItemMoveDirection.InventoryToShieldSlot, KiteShield, 0, ShieldPosition);

    private static Task Move(
        ServiceProvider provider, UserSession player, ItemMoveDirection direction, int itemId, int from, int to)
    {
        var packet = new Packet(GameOpcodes.GS_ITEM_MOVE);
        packet.WriteByte(MoveRequest);
        packet.WriteByte((byte)direction);
        packet.WriteInt(itemId);
        packet.WriteByte((byte)from);
        packet.WriteByte((byte)to);
        return provider.GetRequiredService<IItemPacketCoordinator>().HandleMoveAsync(player.Client, packet);
    }

    private static Task ToggleShield(ServiceProvider provider, UserSession player)
    {
        var packet = new Packet(GameOpcodes.GS_ITEM_MOVE);
        packet.WriteByte(ToggleShieldRequest);
        return provider.GetRequiredService<IItemPacketCoordinator>().HandleMoveAsync(player.Client, packet);
    }

    private static ShieldStanceResult LastStance(List<Packet> sent)
    {
        var packet = sent.Last(packet =>
        {
            packet.ResetOffset();
            return packet.GetOpcode() == (byte)GameOpcodes.GS_ITEM_MOVE
                && packet.ReadByte() == (byte)ItemMoveSubOpcode.ShieldStance;
        });
        packet.ResetOffset();
        packet.ReadByte().Should().Be((byte)ItemMoveSubOpcode.ShieldStance);
        return (ShieldStanceResult)packet.ReadByte();
    }
}
