using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal static class FxTextures
{
    private const string TextureRoot = "res://assets/fx/tex/";
    private const string TextureExtension = ".png";

    private static readonly Dictionary<string, Texture2D?> Textures = new();

    public static Texture2D? Frame(FxPartDef def, int frame) =>
        def.Textures.Length == 0 ? null : Load(def.Textures[Mathf.Clamp(frame, 0, def.Textures.Length - 1)]);

    public static Texture2D? Load(string stem)
    {
        if (Textures.TryGetValue(stem, out var cached)) return cached;
        string path = TextureRoot + stem + TextureExtension;
        var tex = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        Textures[stem] = tex;
        return tex;
    }
}
