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
    private const int KiteShield = 190410000;
    private const int Dagger = 110010000;
    private const int Bow = 160010000;
    private const int MithrilSword = 126410000;
    private const int RoguePauldron = 247001000;

    private const byte SlotEitherHand = 0;
    private const byte SlotLeftHandOnly = 2;
    private const byte SlotTwoHandRight = 3;
    private const byte SlotTwoHandLeft = 4;
    private const byte SlotPauldron = 5;
    private const short ShieldArmour = 50;
    private const short HeavyStrength = 250;
    private const byte LowStrength = 50;
    private const byte TopTier = 6;
    private const byte FirstTier = 1;
    private const byte BelowTopTierLevel = 60;
    private const byte TopTierLevel = 65;

    private const short KarusWarrior = 101;
    private const short KarusRogue = 102;
    private const short KarusMage = 103;
    private const short KarusPriest = 104;

    private const byte MoveRequest = 1;
    private const byte SwapWeaponSetRequest = 4;
    private const byte WeaponSetRightPosition = 0;
    private const byte WeaponSetLeftPosition = 1;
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

    [Fact]
    public async Task ATwoHandedWeaponLeavesTheShieldEquippedButDormant()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9302, KarusWarrior, left: KiteShield);
        Recalculate(provider, warrior);
        var armourWithShield = warrior.Stats.TotalAc;
        Give(warrior, 0, TwoHandSword);

        await Equip(provider, warrior, TwoHandSword, InventoryConstants.RightHand);

        warrior.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(TwoHandSword);
        warrior.Inventory[InventoryConstants.LeftHand].ItemId.Should().Be(KiteShield);
        ShieldRules.IsDormant(warrior.Inventory, GameData(provider)).Should().BeTrue();
        warrior.Stats.TotalAc.Should().BeLessThan(armourWithShield, "a dormant shield adds no armour");
        ShieldRules.Visible(warrior, InventoryConstants.LeftHand, GameData(provider)).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task AShieldCanBeStrappedOnBesideATwoHandedWeapon()
    {
        using var provider = Provider(rulesOn: true);
        var priest = Wielding(provider, 9303, KarusPriest, right: TwoHandSword);
        Give(priest, 0, KiteShield);

        await Equip(provider, priest, KiteShield, InventoryConstants.LeftHand);

        priest.Inventory[InventoryConstants.LeftHand].ItemId.Should().Be(KiteShield);
        ShieldRules.IsDormant(priest.Inventory, GameData(provider)).Should().BeTrue();
    }

    [Theory]
    [InlineData(KarusWarrior, OneHandSword, false)]
    [InlineData(KarusWarrior, KiteShield, true)]
    [InlineData(KarusPriest, Dagger, false)]
    [InlineData(KarusRogue, Dagger, true)]
    [InlineData(KarusRogue, KiteShield, false)]
    [InlineData(KarusMage, Dagger, false)]
    [InlineData(KarusMage, KiteShield, false)]
    public async Task TheLeftHandTakesOnlyWhatTheClassFightsWith(short classId, int itemId, bool equipped)
    {
        using var provider = Provider(rulesOn: true);
        var player = Wielding(provider, 9304, classId);
        Give(player, 0, itemId);

        await Equip(provider, player, itemId, InventoryConstants.LeftHand);

        (player.Inventory[InventoryConstants.LeftHand].ItemId == itemId).Should().Be(equipped);
    }

    [Fact]
    public async Task WeaponsNeedNoStatsWhileArmourStillDoes()
    {
        using var provider = Provider(rulesOn: true);
        var rogue = Wielding(provider, 9305, KarusRogue);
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
        var warrior = Wielding(provider, 9306, KarusWarrior);
        warrior.Level = level;
        Give(warrior, 0, MithrilSword);

        await Equip(provider, warrior, MithrilSword, InventoryConstants.RightHand);

        (warrior.Inventory[InventoryConstants.RightHand].ItemId == MithrilSword).Should().Be(equipped);
    }

    [Fact]
    public async Task AWeaponOfAnotherClassesStyleIsRefused()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9307, KarusWarrior);
        Give(warrior, 0, Bow);

        await Equip(provider, warrior, Bow, InventoryConstants.LeftHand);

        warrior.Inventory[InventoryConstants.LeftHand].IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task AWeaponSetSwapsTheSwordForTheGreatswordAndKeepsTheShield()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9308, KarusWarrior, right: OneHandSword, left: KiteShield, out var sent);
        Give(warrior, 0, TwoHandSword);
        await StoreInWeaponSet(provider, warrior, TwoHandSword, 0, WeaponSetRightPosition);

        await SwapWeaponSet(provider, warrior);

        warrior.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(TwoHandSword);
        warrior.Inventory[InventoryConstants.LeftHand].ItemId.Should().Be(KiteShield);
        warrior.Inventory[InventoryConstants.WeaponSetRight].ItemId.Should().Be(OneHandSword);
        warrior.Inventory[InventoryConstants.WeaponSetLeft].IsEmpty.Should().BeTrue();
        LastWeaponSetResult(sent).Should().Be(WeaponSetResult.Swapped);
    }

    [Fact]
    public async Task ARogueSwapsBothDaggersForTheBow()
    {
        using var provider = Provider(rulesOn: true);
        var rogue = Wielding(provider, 9309, KarusRogue, right: Dagger, left: Dagger, out _);
        Give(rogue, 0, Bow);
        await StoreInWeaponSet(provider, rogue, Bow, 0, WeaponSetLeftPosition);

        await SwapWeaponSet(provider, rogue);

        rogue.Inventory[InventoryConstants.RightHand].IsEmpty.Should().BeTrue();
        rogue.Inventory[InventoryConstants.LeftHand].ItemId.Should().Be(Bow);
        rogue.Inventory[InventoryConstants.WeaponSetRight].ItemId.Should().Be(Dagger);
        rogue.Inventory[InventoryConstants.WeaponSetLeft].ItemId.Should().Be(Dagger);
    }

    [Fact]
    public async Task ASecondSwapInsideTheCooldownIsRefusedWithAReply()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9310, KarusWarrior, right: OneHandSword, left: KiteShield, out var sent);
        Give(warrior, 0, TwoHandSword);
        await StoreInWeaponSet(provider, warrior, TwoHandSword, 0, WeaponSetRightPosition);
        await SwapWeaponSet(provider, warrior);

        _clock.Advance(TimeSpan.FromSeconds(SwapCooldownSeconds - 1));
        await SwapWeaponSet(provider, warrior);

        warrior.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(TwoHandSword);
        LastWeaponSetResult(sent).Should().Be(WeaponSetResult.CoolingDown);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await SwapWeaponSet(provider, warrior);

        warrior.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(OneHandSword);
    }

    [Fact]
    public async Task ASwapWhileCastingIsRefusedWithAReply()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9311, KarusWarrior, right: OneHandSword, left: KiteShield, out var sent);
        Give(warrior, 0, TwoHandSword);
        await StoreInWeaponSet(provider, warrior, TwoHandSword, 0, WeaponSetRightPosition);
        warrior.CastingSkillId = 105505;

        await SwapWeaponSet(provider, warrior);

        warrior.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(OneHandSword);
        LastWeaponSetResult(sent).Should().Be(WeaponSetResult.Busy);
    }

    [Fact]
    public async Task WithTheRulesOffASwapIsAnsweredAsDisabled()
    {
        using var provider = Provider(rulesOn: false);
        var warrior = Wielding(provider, 9312, KarusWarrior, right: OneHandSword, left: KiteShield, out var sent);

        await SwapWeaponSet(provider, warrior);

        LastWeaponSetResult(sent).Should().Be(WeaponSetResult.Disabled);
    }

    [Fact]
    public async Task AWeaponSetRefusesWhatTheClassCannotWield()
    {
        using var provider = Provider(rulesOn: true);
        var mage = Wielding(provider, 9313, KarusMage);
        Give(mage, 0, KiteShield);

        await StoreInWeaponSet(provider, mage, KiteShield, 0, WeaponSetLeftPosition);

        Bag(mage, 0).ItemId.Should().Be(KiteShield);
        mage.Inventory[InventoryConstants.WeaponSetLeft].IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task AWeaponWaitingInTheSetGivesNoStats()
    {
        using var provider = Provider(rulesOn: true);
        var warrior = Wielding(provider, 9314, KarusWarrior);
        Recalculate(provider, warrior);
        var armourBefore = warrior.Stats.TotalAc;
        Give(warrior, 0, KiteShield);

        await StoreInWeaponSet(provider, warrior, KiteShield, 0, WeaponSetLeftPosition);
        Recalculate(provider, warrior);

        warrior.Inventory[InventoryConstants.WeaponSetLeft].ItemId.Should().Be(KiteShield);
        warrior.Stats.TotalAc.Should().Be(armourBefore);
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
              { "Id": {{Dagger}}, "Style": "RogueAssassin", "Tier": {{FirstTier}} },
              { "Id": {{Bow}}, "Style": "RogueArcher", "Tier": {{FirstTier}} },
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

    private static Task StoreInWeaponSet(ServiceProvider provider, UserSession player, int itemId, int bagPosition, byte setPosition) =>
        Move(provider, player, ItemMoveDirection.InventoryToWeaponSet, itemId, bagPosition, setPosition);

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

    private static Task SwapWeaponSet(ServiceProvider provider, UserSession player)
    {
        var packet = new Packet(GameOpcodes.GS_ITEM_MOVE);
        packet.WriteByte(SwapWeaponSetRequest);
        return provider.GetRequiredService<IItemPacketCoordinator>().HandleMoveAsync(player.Client, packet);
    }

    private static WeaponSetResult LastWeaponSetResult(List<Packet> sent)
    {
        var packet = Last(sent, GameOpcodes.GS_ITEM_MOVE)!;
        packet.ReadByte().Should().Be((byte)ItemMoveSubOpcode.WeaponSet);
        return (WeaponSetResult)packet.ReadByte();
    }
}
