using LibreKO.Common.Domain.Services;

namespace LibreKO.Game.Catalog;

public static class RemovedItemNotice
{
    public static string? For(IItemRemap remap, int itemId)
    {
        var kept = remap.Resolve(itemId);
        if (kept == itemId)
            return null;

        return kept == ContentCatalog.NoReplacement
            ? $"Item {itemId} is not part of this game."
            : $"Item {itemId} is not part of this game; its replacement is item {kept}.";
    }
}
