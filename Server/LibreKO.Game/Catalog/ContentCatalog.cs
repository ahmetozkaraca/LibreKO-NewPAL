using System.Text.Json;

namespace LibreKO.Game.Catalog;

internal sealed class ContentCatalog
{
    public const string ItemsFolder = "Items";
    private const string FilePattern = "*.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private ContentCatalog(IReadOnlySet<int> itemIds) => ItemIds = itemIds;

    public IReadOnlySet<int> ItemIds { get; }

    public static ContentCatalog Load(string directory)
    {
        var itemsDirectory = Path.Combine(directory, ItemsFolder);
        if (!Directory.Exists(itemsDirectory))
            throw new InvalidOperationException($"The content catalog in {directory} has no {ItemsFolder} folder.");

        var itemIds = new HashSet<int>();
        foreach (var file in Directory.EnumerateFiles(itemsDirectory, FilePattern).Order(StringComparer.Ordinal))
        {
            foreach (var entry in Read<CatalogItem>(file))
            {
                if (!itemIds.Add(entry.Id))
                    throw new InvalidOperationException(
                        $"Item {entry.Id} is listed more than once in the content catalog ({Path.GetFileName(file)}).");
            }
        }

        if (itemIds.Count == 0)
            throw new InvalidOperationException($"The content catalog in {itemsDirectory} lists no items.");

        return new ContentCatalog(itemIds);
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

    private sealed record CatalogItem(int Id);
}
