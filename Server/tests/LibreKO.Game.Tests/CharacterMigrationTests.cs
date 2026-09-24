using FluentAssertions;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;

namespace LibreKO.Game.Tests;

public sealed class CharacterMigrationTests : GameTestBase, IDisposable
{
    private const int KeptSword = 120310000;
    private const int RetiredSword = 120010000;
    private const int RetiredCostume = 505010000;
    private const int KeptPotion = 389011000;
    private const int KeptSkill = 105500;
    private const int RetiredSkill = 105515;

    private const short KarusMasterKurian = 115;
    private const short KarusMasterWarrior = 106;
    private const short ElMoradKurian = 213;
    private const short ElMoradWarrior = 201;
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

    private ServiceProvider Provider(bool catalogOn, bool kurianEnabled)
    {
        var provider = CreateProvider(
            _ => { },
            configureSettings: settings =>
            {
                settings.Player.KurianEnabled = kurianEnabled;
                settings.Catalog.Enabled = catalogOn;
                settings.Catalog.Directory = _catalogRoot;
                settings.PlayStyles.Enabled = true;
            });

        if (!catalogOn)
            return provider;

        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Items.json"),
            $"[{{ \"Id\": {KeptSword}, \"Style\": \"WarriorDefence\", \"Tier\": 1 }}, {{ \"Id\": {KeptPotion} }}]");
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
