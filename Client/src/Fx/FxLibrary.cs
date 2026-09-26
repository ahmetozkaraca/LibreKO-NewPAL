using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal static class FxLibrary
{
    private static readonly Dictionary<string, FxDefinition?> Definitions = new();
    private static readonly Dictionary<string, FxShapeDef?> Shapes = new();
    private static Dictionary<int, string>? _idNames;

    public static FxDefinition? Definition(string name)
    {
        string stem = name.ToLowerInvariant();
        if (Definitions.TryGetValue(stem, out var cached)) return cached;
        var def = ReadText(FxSources.Resolve(stem + FxSources.JsonExtension, Godot.FileAccess.FileExists)) is { } text
            ? FxDefinitionParser.Parse(text)
            : null;
        Definitions[stem] = def;
        return def;
    }

    public static FxShapeDef? Shape(string meshRef)
    {
        if (Shapes.TryGetValue(meshRef, out var cached)) return cached;
        string relative = FxSources.MeshFolder + meshRef + FxSources.JsonExtension;
        var shape = ReadText(FxSources.Resolve(relative, Godot.FileAccess.FileExists)) is { } text
            ? FxDefinitionParser.ParseShape(text)
            : null;
        Shapes[meshRef] = shape;
        return shape;
    }

    public static string? NameForId(int fxId)
    {
        _idNames ??= FxSources.MergeIds(IdTable(FxSources.OriginalRoot), IdTable(FxSources.RetailRoot));
        return _idNames.TryGetValue(fxId, out var name) ? name : null;
    }

    private static Dictionary<int, string> IdTable(string root) =>
        ReadText(root + FxSources.IdTable) is { } text ? FxDefinitionParser.ParseIdTable(text) : new Dictionary<int, string>();

    private static string? ReadText(string? path)
    {
        if (path == null || !Godot.FileAccess.FileExists(path)) return null;
        using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        return f?.GetAsText();
    }
}
