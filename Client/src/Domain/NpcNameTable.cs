using System.Collections.Generic;
using System.Text.Json;

namespace LibreKO.Domain;

public sealed class NpcNameTable
{
    private const string NpcsKey = "npcs";
    private const string MonstersKey = "monsters";

    public static readonly NpcNameTable Empty = new(new Dictionary<int, string>(), new Dictionary<int, string>());

    private readonly Dictionary<int, string> _npcs;
    private readonly Dictionary<int, string> _monsters;

    private NpcNameTable(Dictionary<int, string> npcs, Dictionary<int, string> monsters)
    {
        _npcs = npcs;
        _monsters = monsters;
    }

    public static NpcNameTable Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Empty;
            return new NpcNameTable(Section(root, NpcsKey), Section(root, MonstersKey));
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    public bool TryGet(int npcId, bool isMonster, out string name)
    {
        var names = isMonster ? _monsters : _npcs;
        if (names.TryGetValue(npcId, out var found) && found.Length > 0)
        {
            name = found;
            return true;
        }

        name = "";
        return false;
    }

    private static Dictionary<int, string> Section(JsonElement root, string key)
    {
        var names = new Dictionary<int, string>();
        if (!root.TryGetProperty(key, out var section) || section.ValueKind != JsonValueKind.Object) return names;
        foreach (var entry in section.EnumerateObject())
        {
            if (int.TryParse(entry.Name, out int id) && entry.Value.ValueKind == JsonValueKind.String)
                names[id] = entry.Value.GetString() ?? "";
        }
        return names;
    }
}
