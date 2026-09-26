using FluentAssertions;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class CharacterMigrationTests : GameTestBase, IDisposable
{
    private const int KeptSword = 120310000;
    private const int RetiredSword = 120010000;
    private const int RetiredCostume = 505010000;
    private const int KeptPotion = 389011000;
    private const int KeptShield = 170110000;
    private const int KeptBow = 160210000;
    private const int KeptSkill = 105500;
    private const int RetiredSkill = 105515;

    private const short KarusMasterKurian = 115;
    private const short KarusMasterWarrior = 106;
    private const short ElMoradKurian = 213;
    private const short ElMoradWarrior = 201;
    private const short KarusRogue = 102;
    private const byte SlotEitherHand = 0;
    private const byte SlotLeftHandOnly = 2;
    private const byte SlotTwoHandLeft = 4;
    private const int BagSlot = InventoryConstants.InventoryStart;

    private readonly string _catalogRoot = Path.Combine(Path.GetTempPath(), "libreko-migration-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_catalogRoot))
            Directory.Delete(_catalogRoot, recursive: true);
    }

    [Theory]
    [InlineData(KarusMasterKurian, (byte)CharacterRace.KarusKurian, KarusMasterWarrior, (byte)CharacterRace.KarusArchTuarek)]
    [InlineData(ElMoradKurian, (byte)CharacterRace.ElMoradPorutu, ElMoradWarrior, (byte)CharacterRace.ElMoradBarbarian)]
    public void ADisabledKurianBecomesAWarriorOfTheSameTier(short classId, byte race, short warrior, byte warriorRace)
    {
        using var provider = Provider(catalogOn: false, kurianEnabled: false);
        var character = new Character { Class = classId, Race = race };

        var migration = Migrate(provider, character, new Warehouse(), new Account());

        migration.CharacterChanged.Should().BeTrue();
        character.Class.Should().Be(warrior);
        character.Race.Should().Be(warriorRace);
    }

    [Fact]
    public void RetiredItemsAreReplacedOrRemovedEverywhereTheyAreKept()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true);
        var character = new Character
        {
            Class = KarusMasterWarrior,
            Items = Items(InventoryConstants.InventoryTotal, (BagSlot, RetiredSword), (BagSlot + 1, RetiredCostume), (BagSlot + 2, KeptPotion)),
        };
        var warehouse = new Warehouse { Items = Items(UserSession.WarehouseMax, (0, RetiredSword)) };

        var migration = Migrate(provider, character, warehouse, new Account());

        migration.Should().Be(new CharacterMigration(true, true, false));
        var bag = Slots(character.Items, InventoryConstants.InventoryTotal);
        bag[BagSlot].ItemId.Should().Be(KeptSword);
        bag[BagSlot + 1].IsEmpty.Should().BeTrue();
        bag[BagSlot + 2].ItemId.Should().Be(KeptPotion);
        Slots(warehouse.Items, UserSession.WarehouseMax)[0].ItemId.Should().Be(KeptSword);
    }

    [Fact]
    public void ACharacterAlreadyOnTheCatalogIsNotRewritten()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true);
        var character = new Character
        {
            Class = KarusMasterWarrior,
            Items = Items(InventoryConstants.InventoryTotal, (BagSlot, KeptSword)),
        };

        Migrate(provider, character, new Warehouse(), new Account()).Should().Be(default(CharacterMigration));
    }

    [Fact]
    public void TheSkillBarLosesRetiredSkillsAndSwapsRetiredItems()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true);
        var character = new Character
        {
            Class = KarusMasterWarrior,
            SkillData = Bar(KeptSkill, RetiredSkill, RetiredSword, 0),
        };

        Migrate(provider, character, new Warehouse(), new Account()).CharacterChanged.Should().BeTrue();

        character.SkillData.Should().Equal(Bar(KeptSkill, 0, KeptSword, 0));
    }

    [Fact]
    public void WithTheCatalogOffNothingIsTouched()
    {
        using var provider = Provider(catalogOn: false, kurianEnabled: true);
        var items = Items(InventoryConstants.InventoryTotal, (BagSlot, RetiredSword));
        var character = new Character { Class = KarusMasterWarrior, Items = items };

        Migrate(provider, character, new Warehouse(), new Account()).Should().Be(default(CharacterMigration));
        character.Items.Should().BeSameAs(items);
    }

    [Fact]
    public void ANewCharacterStartsWithTheCatalogStarterWeapon()
    {
        var inventory = Slots(
            StarterCharacterLoadout.CreateInitialItems(101, new TestItemRemap(new Dictionary<int, int> { [RetiredSword] = KeptSword })),
            InventoryConstants.InventoryTotal);

        inventory.Should().Contain(slot => slot.ItemId == KeptSword);
        inventory.Should().NotContain(slot => slot.ItemId == RetiredSword);
    }

    [Fact]
    public void OldSkillPointsAreClearedOnceSkillsFollowTheLevel()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true);
        var character = new Character { Class = KarusMasterWarrior, SkillPointData = [12, 0, 0, 0, 0, 30, 45, 0, 0] };

        var migration = Migrate(provider, character, new Warehouse(), new Account());

        migration.CharacterChanged.Should().BeTrue();
        character.SkillPointData.Should().OnlyContain(points => points == 0);
    }

    [Fact]
    public void AShieldInTheLeftHandMovesIntoTheShieldSlot()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true, weaponRules: true);
        var character = new Character
        {
            Class = KarusMasterWarrior,
            Items = Items(InventoryConstants.InventoryTotal,
                (InventoryConstants.RightHand, KeptSword), (InventoryConstants.LeftHand, KeptShield)),
        };

        var migration = Migrate(provider, character, new Warehouse(), new Account());

        migration.CharacterChanged.Should().BeTrue();
        var slots = Slots(character.Items, InventoryConstants.InventoryTotal);
        slots[InventoryConstants.RightHand].ItemId.Should().Be(KeptSword);
        slots[InventoryConstants.LeftHand].IsEmpty.Should().BeTrue();
        slots[InventoryConstants.ShieldSlot].ItemId.Should().Be(KeptShield);
    }

    [Fact]
    public void TheOldSpareWeaponsReturnToTheBag()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true, weaponRules: true);
        var character = new Character
        {
            Class = KarusMasterWarrior,
            Items = Items(InventoryConstants.InventoryTotal,
                (InventoryConstants.RightHand, KeptSword),
                (InventoryConstants.ShieldSlot, KeptSword),
                (InventoryConstants.LegacySpareSlot, KeptShield)),
        };

        Migrate(provider, character, new Warehouse(), new Account());

        var slots = Slots(character.Items, InventoryConstants.InventoryTotal);
        slots[InventoryConstants.ShieldSlot].ItemId.Should().Be(KeptShield);
        slots[InventoryConstants.LegacySpareSlot].IsEmpty.Should().BeTrue();
        slots[BagSlot].ItemId.Should().Be(KeptSword);
        slots[InventoryConstants.RightHand].ItemId.Should().Be(KeptSword);
    }

    [Fact]
    public void ARetailBowInTheLeftHandMovesIntoTheMainHand()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true, weaponRules: true);
        var character = new Character
        {
            Class = KarusRogue,
            Items = Items(InventoryConstants.InventoryTotal, (InventoryConstants.LeftHand, KeptBow)),
        };

        Migrate(provider, character, new Warehouse(), new Account());

        var slots = Slots(character.Items, InventoryConstants.InventoryTotal);
        slots[InventoryConstants.RightHand].ItemId.Should().Be(KeptBow);
        slots[InventoryConstants.LeftHand].IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void ALooseWeaponGoesToTheWarehouseWhenTheBagIsFull()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true, weaponRules: true);
        var worn = Enumerable.Range(BagSlot, InventoryConstants.HaveMax)
            .Select(slot => (slot, KeptPotion))
            .Append((InventoryConstants.RightHand, KeptSword))
            .Append((InventoryConstants.LegacySpareSlot, KeptSword))
            .ToArray();
        var character = new Character { Class = KarusMasterWarrior, Items = Items(InventoryConstants.InventoryTotal, worn) };
        var warehouse = new Warehouse();

        var migration = Migrate(provider, character, warehouse, new Account());

        migration.WarehouseChanged.Should().BeTrue();
        Slots(warehouse.Items, UserSession.WarehouseMax)[0].ItemId.Should().Be(KeptSword);
        Slots(character.Items, InventoryConstants.InventoryTotal)[InventoryConstants.LegacySpareSlot].IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void WithTheWeaponRulesOffTheHandsAreLeftAlone()
    {
        using var provider = Provider(catalogOn: true, kurianEnabled: true);
        var items = Items(InventoryConstants.InventoryTotal,
            (InventoryConstants.RightHand, KeptSword), (InventoryConstants.LeftHand, KeptShield));
        var character = new Character { Class = KarusMasterWarrior, Items = items };

        var migration = Migrate(provider, character, new Warehouse(), new Account());

        migration.CharacterChanged.Should().BeFalse();
        character.Items.Should().Equal(items);
    }

    private ServiceProvider Provider(bool catalogOn, bool kurianEnabled, bool weaponRules = false)
    {
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.GetItem(KeptSword).Returns(new ItemData
                {
                    Num = KeptSword, Slot = SlotEitherHand, Kind = (byte)ItemKind.SwordOneHand,
                });
                gameData.GetItem(KeptShield).Returns(new ItemData
                {
                    Num = KeptShield, Slot = SlotLeftHandOnly, Kind = (byte)ItemKind.Shield,
                });
                gameData.GetItem(KeptBow).Returns(new ItemData
                {
                    Num = KeptBow, Slot = SlotTwoHandLeft, Kind = (byte)ItemKind.Bow,
                });
            },
            settings =>
            {
                settings.Player.KurianEnabled = kurianEnabled;
                settings.Catalog.Enabled = catalogOn;
                settings.Catalog.Directory = _catalogRoot;
                settings.PlayStyles.Enabled = true;
                settings.WeaponRules.Enabled = weaponRules;
            });

        if (!catalogOn)
            return provider;

        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Items.json"),
            $"[{{ \"Id\": {KeptSword}, \"Style\": \"WarriorDefence\", \"Tier\": 1 }}, {{ \"Id\": {KeptPotion} }}, " +
            $"{{ \"Id\": {KeptShield}, \"Tier\": 1 }}, {{ \"Id\": {KeptBow}, \"Style\": \"RogueAssassin\", \"Tier\": 1 }}]");
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.RemapFile),
            $"[{{ \"From\": {RetiredSword}, \"To\": {KeptSword} }}, {{ \"From\": {RetiredCostume}, \"To\": 0 }}]");
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile),
            $"[{{ \"Id\": {KeptSkill}, \"Class\": \"Warrior\", \"Page\": \"Style\", \"Style\": \"WarriorAttack\", \"Requirement\": 5 }}]");
        provider.GetRequiredService<CatalogContentFilter>().FilterItems(new Dictionary<int, ItemData>());
        return provider;
    }

    private static CharacterMigration Migrate(ServiceProvider provider, Character character, Warehouse warehouse, Account account) =>
        provider.GetRequiredService<ICharacterContentMigration>().Apply(character, warehouse, account);

    private static byte[] Items(int slotCount, params (int Slot, int ItemId)[] items)
    {
        var slots = new ItemSlot[slotCount];
        for (var index = 0; index < slots.Length; index++)
            slots[index] = new ItemSlot();
        foreach (var (slot, itemId) in items)
        {
            slots[slot].ItemId = itemId;
            slots[slot].Count = 1;
        }

        return UserSessionBinaryState.SerializeSlots(slots);
    }

    private static ItemSlot[] Slots(byte[] data, int slotCount)
    {
        var slots = new ItemSlot[slotCount];
        for (var index = 0; index < slots.Length; index++)
            slots[index] = new ItemSlot();
        UserSessionBinaryState.LoadSlots(slots, data);
        return slots;
    }

    private static byte[] Bar(params int[] entries) => entries.SelectMany(BitConverter.GetBytes).ToArray();
}
