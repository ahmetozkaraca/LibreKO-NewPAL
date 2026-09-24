using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Game.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Catalog;

internal sealed class CatalogContentFilter(
    IOptions<GameServerSettings> options,
    IHostEnvironment environment,
    ILogger<CatalogContentFilter> logger) : IGameContentFilter, IContentCatalogSource, IItemRemap
{
    public ContentCatalog? Current { get; private set; }

    public int Resolve(int itemId) => Current?.Resolve(itemId) ?? itemId;

    public bool IsRetired(int itemId) => Current?.IsRetired(itemId) ?? false;

    public IReadOnlyDictionary<int, ItemData> FilterItems(IReadOnlyDictionary<int, ItemData> items)
    {
        var settings = options.Value.Catalog;
        if (!settings.Enabled)
            return items;

        var catalog = ContentCatalog.Load(ResolveDirectory(settings));
        Current = catalog;
        var kept = new Dictionary<int, ItemData>(catalog.ItemIds.Count);
        var unknown = new List<int>();
        foreach (var itemId in catalog.ItemIds)
        {
            if (items.TryGetValue(itemId, out var item))
                kept[itemId] = item;
            else
                unknown.Add(itemId);
        }

        foreach (var (itemId, item) in items)
        {
            if (catalog.Keeps(itemId))
                kept.TryAdd(itemId, item);
        }

        if (unknown.Count > 0)
        {
            logger.LogWarning(
                "The content catalog lists {Count} items the item table does not have, the lowest being {First}",
                unknown.Count, unknown.Min());
        }

        logger.LogInformation("The content catalog keeps {Kept} of {Total} items", kept.Count, items.Count);
        return kept;
    }

    private string ResolveDirectory(ContentCatalogSettings settings)
    {
        var directory = Path.GetFullPath(settings.Directory, environment.ContentRootPath);
        return Directory.Exists(directory)
            ? directory
            : throw new InvalidOperationException(
                $"The content catalog is enabled but its folder {directory} does not exist.");
    }
}
