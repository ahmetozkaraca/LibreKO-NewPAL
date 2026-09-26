using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace LibreKO.Domain;

public static class WarpData
{
    public readonly struct Destination
    {
        public readonly string Name;
        public readonly string Description;
        public readonly string Image;
        public readonly int MinLevel;
        public readonly int MaxLevel;

        public Destination(string name, string description, string image, int minLevel, int maxLevel)
        {
            Name = name; Description = description; Image = image;
            MinLevel = minLevel; MaxLevel = maxLevel;
        }
    }

    private const string RetailRoot = "res://assets/ui/warp/";
    private const string ListFile = "warps.json";
    private const string ImageExtension = ".png";

    private static readonly Dictionary<int, Destination> _destinations = new();
    private static readonly Dictionary<string, Texture2D?> _images = new();
    private static bool _loaded;

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        foreach (string root in new[] { OriginalArt.WarpRoot, RetailRoot })
        {
            using var f = Godot.FileAccess.Open(root + ListFile, Godot.FileAccess.ModeFlags.Read);
            if (f == null) continue;
            foreach (var (id, destination) in Parse(f.GetAsText(), root))
                _destinations.TryAdd(id, destination);
        }
        if (_destinations.Count == 0) GD.PushWarning("[warp] missing warps.json (run Tools/ContentForge/ui/build.py warps)");
    }

    public static Dictionary<int, Destination> Parse(string json, string imageRoot)
    {
        var parsed = new Dictionary<int, Destination>();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return parsed; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return parsed;
            foreach (var entry in doc.RootElement.EnumerateObject())
            {
                if (!int.TryParse(entry.Name, out int id) || entry.Value.ValueKind != JsonValueKind.Object) continue;
                var d = entry.Value;
                string stem = Text(d, "img");
                parsed[id] = new Destination(
                    Text(d, "n"),
                    Text(d, "d"),
                    stem.Length > 0 ? imageRoot + stem + ImageExtension : "",
                    Number(d, "lo"),
                    Number(d, "hi"));
            }
        }
        return parsed;
    }

    private static string Text(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static int Number(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;

    public static bool TryGet(int warpId, out Destination destination)
    {
        EnsureLoaded();
        return _destinations.TryGetValue(warpId, out destination);
    }

    public static Texture2D? Image(string path)
    {
        if (path.Length == 0) return null;
        if (_images.TryGetValue(path, out var cached)) return cached;
        Texture2D? tex = path.StartsWith(OriginalArt.Root, System.StringComparison.Ordinal)
            ? RuntimeTexture.LoadPng(path)
            : ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        _images[path] = tex;
        return tex;
    }
}
