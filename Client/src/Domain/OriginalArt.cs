using System.Collections.Generic;
using System.Text.Json;

namespace LibreKO.Domain;

public static class OriginalArt
{
    public const string Root = "res://assets/original/";
    public const string CursorRoot = Root + "cursors/";
    public const string TargetRoot = Root + "target/";
    public const string ItemIconRoot = Root + "icons/items/";
    public const string ItemIconIndex = ItemIconRoot + "index.json";
    public const string WarpRoot = Root + "warp/";

    public static Dictionary<int, string> ParseIconIndex(string json)
    {
        var index = new Dictionary<int, string>();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return index; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return index;
            foreach (var entry in doc.RootElement.EnumerateObject())
            {
                if (!int.TryParse(entry.Name, out int id) || entry.Value.ValueKind != JsonValueKind.String) continue;
                string? file = entry.Value.GetString();
                if (!string.IsNullOrEmpty(file)) index[id] = file;
            }
        }
        return index;
    }

    public static string? ItemIconPath(IReadOnlyDictionary<int, string> index, int itemId) =>
        index.TryGetValue(itemId, out var file) ? ItemIconRoot + file : null;
}
