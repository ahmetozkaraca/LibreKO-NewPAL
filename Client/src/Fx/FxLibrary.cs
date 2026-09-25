using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal static class FxLibrary
{
    private const string DefinitionRoot = "res://assets/fx/";
    private const string ShapeRoot = "res://assets/fx/mesh/";
    private const string IdTable = "res://assets/fx/ids.json";
    private const string JsonExtension = ".json";

    private static readonly Dictionary<string, FxDefinition?> Definitions = new();
    private static readonly Dictionary<string, FxShapeDef?> Shapes = new();
    private static Dictionary<int, string>? _idNames;

    public static FxDefinition? Definition(string name)
    {
        string stem = name.ToLowerInvariant();
        if (Definitions.TryGetValue(stem, out var cached)) return cached;
        var def = ReadText(DefinitionRoot + stem + JsonExtension) is { } text ? FxDefinitionParser.Parse(text) : null;
        Definitions[stem] = def;
        return def;
    }

    public static FxShapeDef? Shape(string meshRef)
    {
        if (Shapes.TryGetValue(meshRef, out var cached)) return cached;
        var shape = ReadText(ShapeRoot + meshRef + JsonExtension) is { } text ? FxDefinitionParser.ParseShape(text) : null;
        Shapes[meshRef] = shape;
        return shape;
    }

    public static string? NameForId(int fxId)
    {
        _idNames ??= ReadText(IdTable) is { } text ? FxDefinitionParser.ParseIdTable(text) : new Dictionary<int, string>();
        return _idNames.TryGetValue(fxId, out var name) ? name : null;
    }

    private static string? ReadText(string path)
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        return f?.GetAsText();
    }
}
