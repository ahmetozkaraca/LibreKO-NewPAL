using Godot;
using System.Collections.Generic;

namespace LibreKO;

public static class Fx
{
    private const int PoolPerKey = 12;
    private const int PoolTotal = 320;
    private const float WarmDistance = 3f;
    private const float WarmScale = 0.001f;
    private const float GlowAlphaGain = 2.0f;
    private const float GlowRgbGain = 1.5f;
    private const int OpaqueAlphaFloor = 250;
    private const int FxSiblingWinnerPriority = 1;
    private const int SrcBlendSrcAlpha = 2;

    private static readonly Dictionary<string, FxDefinition?> Definitions = new();
    private static readonly Dictionary<string, FxShapeDef?> Shapes = new();
    private static readonly Dictionary<string, Texture2D?> Textures = new();
    private static readonly Dictionary<ulong, Texture2D> GlowCache = new();
    private static readonly Dictionary<ulong, Texture2D> SrcColorCache = new();
    private static readonly FxPool<FxPoolKey, FxInstance> Pool = new(PoolPerKey, PoolTotal);
    private static Dictionary<int, string>? _idNames;
    internal static bool ShuttingDown { get; private set; }

    public static void BeginShutdown(Node? root)
    {
        ShuttingDown = true;
        FxRegistry.Clear();
        FxSystem.Stop();
        foreach (var pooled in Pool.Drain())
            if (GodotObject.IsInstanceValid(pooled)) pooled.Free();
        if (root == null) return;
        StopFxUnder(root);
    }

    public static float AuthoredVelocity(string name) => Definition(name)?.Velocity ?? 0f;

    public static float AuthoredCentreY(string name) => Definition(name)?.CentreY ?? 0f;

    public static Node3D? Spawn(string name, Node parent, Vector3 pos, bool oneShot = false,
        float sizeScale = 1f, bool forceAdditive = false) =>
        Place(name, parent, pos, oneShot, sizeScale, forceAdditive, FxGrade.Full, budgeted: false);

    internal static FxInstance? Place(string name, Node parent, Vector3 pos, bool oneShot, float sizeScale,
        bool forceAdditive, FxGrade grade, bool budgeted)
    {
        if (ShuttingDown || grade == FxGrade.Skip) return null;
        var watch = Diag.Watch();
        var def = Definition(name);
        if (def == null)
        {
            GD.PushWarning($"[fx] no baked descriptor for '{name}'");
            return null;
        }
        FxSystem.Ensure();
        bool lite = grade == FxGrade.Lite;
        var root = Take(name, def, new FxPoolKey(def, sizeScale, forceAdditive, lite));
        root.Launch(pos, oneShot ? def.OneShotLife(lite) : def.Life, oneShot, budgeted);
        parent.AddChild(root);
        Diag.Slow($"fx spawn {name}", watch);
        return FxRegistry.Track(root, name, "baked");
    }

    public static void Recycle(Node3D node)
    {
        if (node is not FxInstance root)
        {
            node.QueueFree();
            return;
        }
        root.Poolable = true;
        Release(root);
    }

    internal static void Release(FxInstance root)
    {
        if (root.Parked || root.IsQueuedForDeletion()) return;
        FxRegistry.Untrack(root);
        root.DropAnchor();
        if (!root.Poolable || ShuttingDown)
        {
            root.QueueFree();
            return;
        }
        root.GetParent()?.RemoveChild(root);
        root.Parked = true;
        if (Pool.Return(root.Key, root) is { } evicted) evicted.Free();
    }

    public static void Warm(IEnumerable<string> names, Node3D camera)
    {
        if (ShuttingDown) return;
        FxSystem.Ensure();
        var holder = new Node3D
        {
            Name = "FxWarm",
            Position = new Vector3(0f, 0f, -WarmDistance),
            Scale = Vector3.One * WarmScale,
        };
        camera.AddChild(holder);
        foreach (var name in names)
        {
            if (Definition(name) is not { } def) continue;
            var root = Take(name, def, new FxPoolKey(def, 1f, false, false));
            root.Launch(Vector3.Zero, def.Life, poolable: true, budgeted: false);
            holder.AddChild(root);
            root.Reveal();
            FxSystem.Warm(root);
        }
        FxSystem.Warm(holder);
    }

    private static FxInstance Take(string name, FxDefinition def, FxPoolKey key) =>
        Pool.TryTake(key, out var pooled) && GodotObject.IsInstanceValid(pooled) ? pooled : Build(name, def, key);

    private static FxInstance Build(string name, FxDefinition def, FxPoolKey key)
    {
        var root = new FxInstance { Name = $"fx_{name}", AuthoredVelocity = def.Velocity, Key = key };
        foreach (var part in def.Parts)
        {
            if (key.Lite && part.LiteSkips) continue;
            bool additive = part.Additive || key.Additive;
            Node3D? node = null;
            try
            {
                node = part.Kind switch
                {
                    FxPartKind.Particles => FxParticles.Build(part, key.Scale, additive, key.Lite),
                    FxPartKind.Billboard or FxPartKind.Ground => FxBillboard.Build(part, key.Scale, additive),
                    FxPartKind.Mesh => FxMesh.Build(part, key.Scale, additive),
                    _ => null,
                };
            }
            catch (System.Exception e) { GD.PushWarning($"[fx] part build failed in '{name}': {e.Message}"); }
            if (node != null) root.AddPart(node);
        }
        return root;
    }

    private static void StopFxUnder(Node node)
    {
        if (node is GpuParticles3D particles)
            particles.Emitting = false;
        if ((node is FxInstance or FxWeaponGlow || node.Name.ToString().StartsWith("fx_"))
            && GodotObject.IsInstanceValid(node))
        {
            node.QueueFree();
            return;
        }
        foreach (var child in node.GetChildren())
            StopFxUnder(child);
    }

    internal static void ApplyRenderFlags(StandardMaterial3D mat, FxPartDef def)
    {
        mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        // Measured: DepthDrawModeEnum.Always punches a black hole through the world — FX_CONTINUATION_HANDOFF §4r.
        mat.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
        mat.RenderPriority = def.WritesDepth ? FxSiblingWinnerPriority : 0;
        mat.NoDepthTest = def.NoDepthTest;
        mat.CullMode = def.DoubleSided
            ? BaseMaterial3D.CullModeEnum.Disabled
            : BaseMaterial3D.CullModeEnum.Back;
    }

    internal static StandardMaterial3D MakeMaterial(FxPartDef def, bool additive, Texture2D? tex)
    {
        bool blendAdd = additive || def.SrcColorOverInv;
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BlendMode = blendAdd ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
            DisableFog = blendAdd,
            VertexColorUseAsAlbedo = true,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Disabled,
            BillboardKeepScale = true,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            AlbedoColor = Colors.White,
        };
        ApplyRenderFlags(mat, def);
        if (tex != null) mat.AlbedoTexture = TextureForBlend(tex, blendAdd, def.SrcBlend, def.DestBlend);
        return mat;
    }

    internal static Texture2D GlowAlpha(Texture2D src)
    {
        ulong key = src.GetRid().Id;
        if (GlowCache.TryGetValue(key, out var cached)) return cached;
        var result = Rewrite(src, GlowPixels);
        GlowCache[key] = result;
        return result;
    }

    internal static Texture2D SrcColorSquared(Texture2D src)
    {
        ulong key = src.GetRid().Id;
        if (SrcColorCache.TryGetValue(key, out var cached)) return cached;
        var result = Rewrite(src, SrcColorPixels);
        SrcColorCache[key] = result;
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
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] <= OpaqueAlphaFloor) { translucent = true; break; }
        if (!translucent)
        {
            for (int i = 0; i < rgba.Length; i += 4)
            {
                byte lum = System.Math.Max(rgba[i], System.Math.Max(rgba[i + 1], rgba[i + 2]));
                rgba[i] = Gain(rgba[i], GlowRgbGain);
                rgba[i + 1] = Gain(rgba[i + 1], GlowRgbGain);
                rgba[i + 2] = Gain(rgba[i + 2], GlowRgbGain);
                rgba[i + 3] = Gain(lum, GlowAlphaGain);
            }
            return true;
        }
        bool changed = false;
        for (int i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] == byte.MaxValue) continue;
            rgba[i] = Gain(rgba[i], GlowAlphaGain);
            changed = true;
        }
        return changed;
    }

    private static bool SrcColorPixels(byte[] rgba)
    {
        for (int i = 0; i < rgba.Length; i += 4)
        {
            float a = rgba[i + 3] / 255f;
            rgba[i] = Square(rgba[i] / 255f * a);
            rgba[i + 1] = Square(rgba[i + 1] / 255f * a);
            rgba[i + 2] = Square(rgba[i + 2] / 255f * a);
            rgba[i + 3] = byte.MaxValue;
        }
        return true;
    }

    private static byte Gain(byte value, float gain) =>
        (byte)Mathf.Min(byte.MaxValue, Mathf.RoundToInt(value * gain));

    private static byte Square(float value) =>
        (byte)Mathf.Clamp(Mathf.RoundToInt(value * value * byte.MaxValue), 0, byte.MaxValue);

    internal static Texture2D TextureForBlend(Texture2D src, bool additive, int srcBlend, int destBlend) =>
        FxPartDef.IsSrcColorOverInv(srcBlend, destBlend) ? GlowAlpha(src)
        : !additive ? src
        : srcBlend == SrcBlendSrcAlpha ? src
        : srcBlend == FxPartDef.SrcBlendSrcColor ? SrcColorSquared(src)
        : src;

    internal static Texture2D? FrameTexture(FxPartDef def, int frame) =>
        def.Textures.Length == 0 ? null : Texture(def.Textures[Mathf.Clamp(frame, 0, def.Textures.Length - 1)]);

    internal static Texture2D? Texture(string stem)
    {
        if (Textures.TryGetValue(stem, out var cached)) return cached;
        string path = $"res://assets/fx/tex/{stem}.png";
        var tex = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        Textures[stem] = tex;
        return tex;
    }

    internal static Vector3 ReadVec3(Godot.Collections.Dictionary p, string key)
    {
        if (!p.ContainsKey(key)) return Vector3.Zero;
        var a = p[key].AsGodotArray();
        return a.Count == 3
            ? new Vector3((float)a[0].AsDouble(), (float)a[1].AsDouble(), (float)a[2].AsDouble())
            : Vector3.Zero;
    }

    public static bool Has(string name) => Definition(name) != null;

    public static string? NameForId(int fxId)
    {
        if (_idNames == null)
        {
            _idNames = new Dictionary<int, string>();
            const string path = "res://assets/fx/ids.json";
            if (Godot.FileAccess.FileExists(path))
            {
                using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
                if (f != null)
                {
                    var parsed = Json.ParseString(f.GetAsText());
                    if (parsed.VariantType == Variant.Type.Dictionary)
                    {
                        foreach (var kv in parsed.AsGodotDictionary())
                        {
                            if (int.TryParse(kv.Key.AsString(), out int id))
                                _idNames[id] = kv.Value.AsString();
                        }
                    }
                }
            }
        }
        return _idNames.TryGetValue(fxId, out var name) ? name : null;
    }

    internal static FxDefinition? Definition(string name)
    {
        string stem = name.ToLowerInvariant();
        if (Definitions.TryGetValue(stem, out var cached)) return cached;
        var def = ReadText($"res://assets/fx/{stem}.json") is { } text ? FxDefinitionParser.Parse(text) : null;
        Definitions[stem] = def;
        return def;
    }

    internal static FxShapeDef? Shape(string meshRef)
    {
        if (Shapes.TryGetValue(meshRef, out var cached)) return cached;
        var shape = ReadText($"res://assets/fx/mesh/{meshRef}.json") is { } text ? FxDefinitionParser.ParseShape(text) : null;
        Shapes[meshRef] = shape;
        return shape;
    }

    private static string? ReadText(string path)
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        return f?.GetAsText();
    }
}
