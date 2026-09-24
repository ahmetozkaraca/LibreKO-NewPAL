using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentAssertions;
using LibreKO.Game.Catalog;
using LibreKO.Game.World;

namespace LibreKO.Game.Tests;

public sealed class CatalogDataTests
{
    private const string WeaponsFile = "Weapons.json";
    private const string RemapFile = "Remap.json";
    private const string IdKey = "Id";
    private const string TierKey = "Tier";
    private const string FromKey = "From";
    private const string ToKey = "To";
    private const int FirstTier = 1;
    private const int LastTier = 6;
    private const int RemovedItem = 0;

    private static readonly string[] EquipmentFiles = [WeaponsFile, "Shields.json", "Armor.json", "Accessories.json"];
    private static readonly string[] CatalogPath = ["..", "..", "LibreKO.Game", "Seed", "Catalog"];

    [Fact]
    public void TheShippedCatalogLoads()
    {
        var catalog = ContentCatalog.Load(CatalogDirectory());

        catalog.ItemIds.Should().NotBeEmpty();
    }

    [Fact]
    public void EveryShippedWeaponCarriesAStyle()
    {
        var catalog = ContentCatalog.Load(CatalogDirectory());
        var weaponIds = ReadRows(ItemsFile(WeaponsFile)).Select(row => row.GetProperty(IdKey).GetInt32()).ToList();

        weaponIds.Should().NotBeEmpty();
        weaponIds.Should().OnlyContain(id => catalog.StyleOf(id) != WeaponStyle.None);
    }

    [Fact]
    public void EveryShippedEquipmentPieceHasATier()
    {
        foreach (var file in EquipmentFiles)
        {
            foreach (var row in ReadRows(ItemsFile(file)))
            {
                var id = row.GetProperty(IdKey).GetInt32();
                row.TryGetProperty(TierKey, out var tier).Should().BeTrue($"item {id} in {file} needs a tier");
                tier.ValueKind.Should().Be(JsonValueKind.Number);
                tier.GetInt32().Should().BeInRange(FirstTier, LastTier, $"item {id} in {file}");
            }
        }
    }

    [Fact]
    public void EveryShippedRemapPointsFromARemovedItemToACatalogItem()
    {
        var catalog = ContentCatalog.Load(CatalogDirectory());
        var remaps = ReadRows(Path.Combine(CatalogDirectory(), RemapFile));

        remaps.Should().NotBeEmpty();
        foreach (var remap in remaps)
        {
            var from = remap.GetProperty(FromKey).GetInt32();
            var to = remap.GetProperty(ToKey).GetInt32();
            catalog.ItemIds.Should().NotContain(from);
            if (to != RemovedItem)
                catalog.ItemIds.Should().Contain(to, $"item {from} is remapped to it");
        }
    }

    private static List<JsonElement> ReadRows(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        return document.RootElement.EnumerateArray().Select(row => row.Clone()).ToList();
    }

    private static string ItemsFile(string file) =>
        Path.Combine(CatalogDirectory(), ContentCatalog.ItemsFolder, file);

    private static string CatalogDirectory([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine([Path.GetDirectoryName(source)!, .. CatalogPath]));
}
