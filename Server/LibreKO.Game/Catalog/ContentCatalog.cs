using System.Text.Json;
using System.Text.Json.Serialization;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Game.World;

namespace LibreKO.Game.Catalog;

public sealed class ContentCatalog
{
    public const string ItemsFolder = "Items";
    public const string RemapFile = "Remap.json";
    public const int NoReplacement = 0;
    private const string FilePattern = "*.json";

    private static readonly HashSet<int> VirtualItems =
    [
        InventoryConstants.ItemGold, InventoryConstants.ItemQuestCount, InventoryConstants.ItemLadderPoint,
        .. InventoryConstants.QuestVirtualRewardIds,
    ];

    private readonly IReadOnlyDictionary<int, int> _remap;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    private ContentCatalog(
        IReadOnlySet<int> itemIds,
        IReadOnlyDictionary<int, WeaponStyle> weaponStyles,
        IReadOnlyDictionary<int, byte> tiers,
        IReadOnlyDictionary<int, int> remap)
    {
        ItemIds = itemIds;
        WeaponStyles = weaponStyles;
        Tiers = tiers;
        _remap = remap;
    }

    public IReadOnlySet<int> ItemIds { get; }

    public IReadOnlyDictionary<int, WeaponStyle> WeaponStyles { get; }

    public IReadOnlyDictionary<int, byte> Tiers { get; }

    public WeaponStyle StyleOf(int itemId) =>
        WeaponStyles.TryGetValue(itemId, out var style) ? style : WeaponStyle.None;

    public byte TierOf(int itemId) =>
        Tiers.TryGetValue(itemId, out var tier) ? tier : CatalogTier.None;

    public bool Keeps(int itemId) => ItemIds.Contains(itemId) || VirtualItems.Contains(itemId);

    public int Resolve(int itemId) =>
        Keeps(itemId) ? itemId : _remap.GetValueOrDefault(itemId, NoReplacement);

    public bool IsRetired(int itemId) =>
        _remap.TryGetValue(itemId, out var replacement) && replacement == NoReplacement;

    public static ContentCatalog Load(string directory)
    {
        var itemsDirectory = Path.Combine(directory, ItemsFolder);
        if (!Directory.Exists(itemsDirectory))
            throw new InvalidOperationException($"The content catalog in {directory} has no {ItemsFolder} folder.");

        var itemIds = new HashSet<int>();
        var weaponStyles = new Dictionary<int, WeaponStyle>();
        var tiers = new Dictionary<int, byte>();
        foreach (var file in Directory.EnumerateFiles(itemsDirectory, FilePattern).Order(StringComparer.Ordinal))
        {
            foreach (var entry in Read<CatalogItem>(file))
            {
                if (!itemIds.Add(entry.Id))
                    throw new InvalidOperationException(
                        $"Item {entry.Id} is listed more than once in the content catalog ({Path.GetFileName(file)}).");

                if (entry.Style != WeaponStyle.None)
                    weaponStyles[entry.Id] = entry.Style;

                if (!CatalogTier.IsValid(entry.Tier))
                    throw new InvalidOperationException(
                        $"Item {entry.Id} has tier {entry.Tier} in {Path.GetFileName(file)}; tiers run up to {CatalogTier.Highest}.");

                if (entry.Tier != CatalogTier.None)
                    tiers[entry.Id] = entry.Tier;
            }
        }

        if (itemIds.Count == 0)
            throw new InvalidOperationException($"The content catalog in {itemsDirectory} lists no items.");

        return new ContentCatalog(itemIds, weaponStyles, tiers, LoadRemap(directory, itemIds));
    }

    private static Dictionary<int, int> LoadRemap(string directory, HashSet<int> itemIds)
    {
        var remap = new Dictionary<int, int>();
        var file = Path.Combine(directory, RemapFile);
        if (!File.Exists(file))
            return remap;

        foreach (var entry in Read<CatalogRemap>(file))
        {
            if (itemIds.Contains(entry.From) || VirtualItems.Contains(entry.From))
                throw new InvalidOperationException(
                    $"The content catalog file {RemapFile} remaps item {entry.From}, which the catalog keeps.");

            if (entry.To != NoReplacement && !itemIds.Contains(entry.To))
                throw new InvalidOperationException(
                    $"The content catalog file {RemapFile} maps item {entry.From} to {entry.To}, which the catalog does not keep.");

            if (!remap.TryAdd(entry.From, entry.To))
                throw new InvalidOperationException(
                    $"Item {entry.From} is remapped more than once in the content catalog file {RemapFile}.");
        }

        return remap;
    }

    private static List<T> Read<T>(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<List<T>>(File.ReadAllText(file), JsonOptions) ?? [];
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"The content catalog file {Path.GetFileName(file)} is not valid: {exception.Message}", exception);
        }
    }

    private sealed record CatalogItem(int Id, WeaponStyle Style = WeaponStyle.None, byte Tier = CatalogTier.None);

    private sealed record CatalogRemap(int From, int To);
}
