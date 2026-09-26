using System.Collections.Generic;

namespace LibreKO;

public static class FxSources
{
    public const string OriginalRoot = "res://assets/original/fx/";
    public const string RetailRoot = "res://assets/fx/";
    public const string MeshFolder = "mesh/";
    public const string TextureFolder = "tex/";
    public const string IdTable = "ids.json";
    public const string SkillTable = "skills.json";
    public const string JsonExtension = ".json";
    public const string TextureExtension = ".png";

    public static readonly string[] Roots = { OriginalRoot, RetailRoot };

    public static string? Resolve(string relative, System.Func<string, bool> exists)
    {
        foreach (var root in Roots)
            if (exists(root + relative))
                return root + relative;
        return null;
    }

    public static bool IsOriginal(string path) => path.StartsWith(OriginalRoot, System.StringComparison.Ordinal);

    public static Dictionary<int, string> MergeIds(Dictionary<int, string> original, Dictionary<int, string> retail)
    {
        var merged = new Dictionary<int, string>(retail);
        foreach (var (id, name) in original) merged[id] = name;
        return merged;
    }
}
