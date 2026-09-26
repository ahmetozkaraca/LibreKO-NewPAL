using System.Collections.Generic;
using Godot;

namespace LibreKO.Domain;

public static class GameDataFiles
{
    public const string Items = "res://assets/original/data/items.json";
    public const string Skills = "res://assets/original/data/skills.json";
    public const string LegacyItems = "res://assets/items/items.json";
    public const string LegacySkills = "res://assets/skills/skills.json";

    public static readonly IReadOnlyList<string> LegacyItemKeys = ["icon"];

    public static readonly IReadOnlyList<string> LegacySkillKeys =
    [
        "selfFx", "selfAnim1", "selfAnim2", "targetAnim", "anim1H", "anim2H", "animJamadar",
        "selfFx1Id", "selfFx1", "selfPart1", "selfFx2Id", "selfFx2", "selfPart2",
        "flyingFxId", "flyingFx", "targetFxId", "targetFx", "targetPart", "before", "target",
    ];

    public static Godot.Collections.Dictionary? Read(string path)
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (f == null) return null;
        var parsed = Json.ParseString(f.GetAsText());
        return parsed.VariantType == Variant.Type.Dictionary ? parsed.AsGodotDictionary() : null;
    }

    public static Godot.Collections.Dictionary WithLegacy(
        Godot.Collections.Dictionary own, Godot.Collections.Dictionary? legacy, IReadOnlyList<string> keys)
    {
        if (legacy == null) return own;
        foreach (var key in keys)
            if (!own.ContainsKey(key) && legacy.ContainsKey(key))
                own[key] = legacy[key];
        return own;
    }
}
