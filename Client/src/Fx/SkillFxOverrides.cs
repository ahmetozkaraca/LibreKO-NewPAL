using System.Collections.Generic;
using System.Text.Json;
using LibreKO.Domain;

namespace LibreKO;

public static class SkillFxOverrides
{
    public sealed record Entry(string? SelfFx1, int SelfPart1, string? SelfFx2, int SelfPart2, string? FlyingFx,
        string? TargetFx, int TargetPart);

    public static Dictionary<int, Entry> Parse(string json)
    {
        var entries = new Dictionary<int, Entry>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return entries;
            foreach (var skill in doc.RootElement.EnumerateObject())
            {
                if (!int.TryParse(skill.Name, out int id) || skill.Value.ValueKind != JsonValueKind.Object) continue;
                var o = skill.Value;
                entries[id] = new Entry(Str(o, "selfFx1"), Int(o, "selfPart1"), Str(o, "selfFx2"), Int(o, "selfPart2"),
                    Str(o, "flyingFx"), Str(o, "targetFx"), Int(o, "targetPart"));
            }
        }
        catch (JsonException)
        {
        }
        return entries;
    }

    public static void Apply(SkillData.Skill skill, Entry entry)
    {
        skill.SelfFx1 = entry.SelfFx1;
        skill.SelfPart1 = entry.SelfPart1;
        skill.SelfFx2 = entry.SelfFx2;
        skill.SelfPart2 = entry.SelfPart2;
        skill.TargetFx = entry.TargetFx;
        skill.TargetPart = entry.TargetPart;
        if (entry.FlyingFx != null && (skill.FlyingFx != null || skill.Type1 == MagicType.Ranged))
            skill.FlyingFx = entry.FlyingFx;
    }

    public static void ApplyAll(IEnumerable<SkillData.Skill> skills, Dictionary<int, Entry> entries)
    {
        foreach (var skill in skills)
            if (entries.TryGetValue(skill.Id, out var entry))
                Apply(skill, entry);
    }

    public static Dictionary<int, Entry> Load()
    {
        string path = FxSources.OriginalRoot + FxSources.SkillTable;
        if (!Godot.FileAccess.FileExists(path)) return new Dictionary<int, Entry>();
        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        return file == null ? new Dictionary<int, Entry>() : Parse(file.GetAsText());
    }

    private static string? Str(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int Int(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
}
