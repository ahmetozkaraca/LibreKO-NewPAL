using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal static class FxTextures
{
    private const float GlowAlphaGain = 2.0f;
    private const float GlowRgbGain = 1.5f;
    private const int OpaqueAlphaFloor = 250;
    private const int SrcBlendSrcAlpha = 2;
    private const int Channels = 4;
    private const int Green = 1;
    private const int Blue = 2;
    private const int Alpha = 3;
    private const float ByteScale = byte.MaxValue;

    private static readonly Dictionary<string, Texture2D?> Textures = new();
    private static readonly Dictionary<ulong, Texture2D> GlowCache = new();
    private static readonly Dictionary<ulong, Texture2D> SrcColorCache = new();

    public static Texture2D? Frame(FxPartDef def, int frame) =>
        def.Textures.Length == 0 ? null : Load(def.Textures[Mathf.Clamp(frame, 0, def.Textures.Length - 1)]);

    public static Texture2D? Load(string stem)
    {
        if (Textures.TryGetValue(stem, out var cached)) return cached;
        string relative = FxSources.TextureFolder + stem + FxSources.TextureExtension;
        string? path = FxSources.Resolve(relative, p => FxSources.IsOriginal(p) ? Godot.FileAccess.FileExists(p) : ResourceLoader.Exists(p));
        Texture2D? tex = path == null ? null
            : FxSources.IsOriginal(path) ? RawPng.Load(path, mipmaps: true)
            : ResourceLoader.Load<Texture2D>(path);
        Textures[stem] = tex;
        return tex;
    }

    public static Texture2D ForBlend(Texture2D src, bool additive, int srcBlend, int destBlend) =>
        FxPartDef.IsSrcColorOverInv(srcBlend, destBlend) ? Cached(GlowCache, src, GlowPixels)
        : !additive ? src
        : srcBlend == SrcBlendSrcAlpha ? src
        : srcBlend == FxPartDef.SrcBlendSrcColor ? Cached(SrcColorCache, src, SrcColorPixels)
        : src;

    private static Texture2D Cached(Dictionary<ulong, Texture2D> cache, Texture2D src, System.Func<byte[], bool> rewrite)
    {
        ulong key = src.GetRid().Id;
        if (cache.TryGetValue(key, out var cached)) return cached;
        var result = Rewrite(src, rewrite);
        cache[key] = result;
        return result;
    }

    private static Texture2D Rewrite(Texture2D src, System.Func<byte[], bool> rewrite)
    {
        var img = src.GetImage();
        if (img == null) return src;
        if (img.IsCompressed()) img.Decompress();
        if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
        var data = img.GetData();
        if (!rewrite(data)) return src;
        img.SetData(img.GetWidth(), img.GetHeight(), img.HasMipmaps(), Image.Format.Rgba8, data);
        return ImageTexture.CreateFromImage(img);
    }

    private static bool GlowPixels(byte[] rgba)
    {
        bool translucent = false;
        for (int i = Alpha; i < rgba.Length; i += Channels)
            if (rgba[i] <= OpaqueAlphaFloor) { translucent = true; break; }
        if (!translucent)
        {
            for (int i = 0; i < rgba.Length; i += Channels)
            {
                byte lum = System.Math.Max(rgba[i], System.Math.Max(rgba[i + Green], rgba[i + Blue]));
                rgba[i] = Gain(rgba[i], GlowRgbGain);
                rgba[i + Green] = Gain(rgba[i + Green], GlowRgbGain);
                rgba[i + Blue] = Gain(rgba[i + Blue], GlowRgbGain);
                rgba[i + Alpha] = Gain(lum, GlowAlphaGain);
            }
            return true;
        }
        bool changed = false;
        for (int i = Alpha; i < rgba.Length; i += Channels)
        {
            if (rgba[i] == byte.MaxValue) continue;
            rgba[i] = Gain(rgba[i], GlowAlphaGain);
            changed = true;
        }
        return changed;
    }

    private static bool SrcColorPixels(byte[] rgba)
    {
        for (int i = 0; i < rgba.Length; i += Channels)
        {
            float a = rgba[i + Alpha] / ByteScale;
            rgba[i] = Square(rgba[i] / ByteScale * a);
            rgba[i + Green] = Square(rgba[i + Green] / ByteScale * a);
            rgba[i + Blue] = Square(rgba[i + Blue] / ByteScale * a);
            rgba[i + Alpha] = byte.MaxValue;
        }
        return true;
    }

    private static byte Gain(byte value, float gain) =>
        (byte)Mathf.Min(byte.MaxValue, Mathf.RoundToInt(value * gain));

    private static byte Square(float value) =>
        (byte)Mathf.Clamp(Mathf.RoundToInt(value * value * byte.MaxValue), 0, byte.MaxValue);
}
