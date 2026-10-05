using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace LibreKO;

public static class FxDefinitionParser
{
    private const int GatherEmitType = 2;
    private const string RenderFlagsKey = "renderFlags";
    private const float MinPlugScale = 0.0001f;
    private const int NoBone = -1;

    public static FxDefinition? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var def = new FxDefinition
            {
                Name = Str(root, "name") ?? "",
                ScaleMode = Int(root, "scaleMode", 0),
                Life = Real(root, "life"),
                Velocity = Real(root, "velocity"),
                CentreY = Real(root, "centreY"),
            };
            var parts = new List<FxPartDef>();
            if (root.TryGetProperty("parts", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var p in list.EnumerateArray())
                    if (p.ValueKind == JsonValueKind.Object)
                        parts.Add(Part(p, parts.Count));
            def.Parts = parts.ToArray();
            return def;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static FxShapeDef? ParseShape(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var shape = new FxShapeDef
            {
                WholeFrame = Real(root, "wholeFrame"),
                PosKeys = VecKeys(root, "posKeys"),
                RotKeys = QuatKeys(root, "rotKeys"),
                ScaleKeys = VecKeys(root, "scaleKeys"),
                PosRate = Real(root, "posRate", FxShapeDef.KeyRateDefault),
                RotRate = Real(root, "rotRate", FxShapeDef.KeyRateDefault),
                ScaleRate = Real(root, "scaleRate", FxShapeDef.KeyRateDefault),
            };
            if (root.TryGetProperty("base", out var b) && b.ValueKind == JsonValueKind.Object)
            {
                shape.BaseScale = Vec3(b, "scale", Vector3.One);
                if (Floats(b, "rot") is { Length: 4 } q)
                    shape.BaseRot = new Quaternion(q[0], q[1], q[2], q[3]).Normalized();
            }
            var surfaces = new List<FxShapeSurface>();
            if (root.TryGetProperty("parts", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var sp in list.EnumerateArray())
                    if (sp.ValueKind == JsonValueKind.Object && Surface(sp) is { } surface)
                        surfaces.Add(surface);
            shape.Surfaces = surfaces.ToArray();
            return shape;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static Dictionary<int, string> ParseIdTable(string json)
    {
        var names = new Dictionary<int, string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return names;
            foreach (var entry in doc.RootElement.EnumerateObject())
                if (int.TryParse(entry.Name, out int id) && entry.Value.ValueKind == JsonValueKind.String
                    && entry.Value.GetString() is { } name)
                    names[id] = name;
        }
        catch (JsonException)
        {
        }
        return names;
    }

    public static FxPlugDef[] ParsePlugs(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? Plugs(doc.RootElement, "parts")
                : System.Array.Empty<FxPlugDef>();
        }
        catch (JsonException)
        {
            return System.Array.Empty<FxPlugDef>();
        }
    }

    public static Dictionary<int, FxPlugDef[][]> ParsePlugSets(string json, string[] variants)
    {
        var sets = new Dictionary<int, FxPlugDef[][]>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return sets;
            foreach (var entry in doc.RootElement.EnumerateObject())
            {
                if (!int.TryParse(entry.Name, out int id) || entry.Value.ValueKind != JsonValueKind.Object) continue;
                var set = new FxPlugDef[variants.Length][];
                for (int v = 0; v < variants.Length; v++) set[v] = Plugs(entry.Value, variants[v]);
                sets[id] = set;
            }
        }
        catch (JsonException)
        {
        }
        return sets;
    }

    private static FxPlugDef[] Plugs(JsonElement o, string key)
    {
        if (!o.TryGetProperty(key, out var list) || list.ValueKind != JsonValueKind.Array)
            return System.Array.Empty<FxPlugDef>();
        var plugs = new List<FxPlugDef>();
        foreach (var p in list.EnumerateArray())
        {
            if (p.ValueKind != JsonValueKind.Object || Str(p, "fx") is not { Length: > 0 } fx) continue;
            float scale = Real(p, "scale", 1f);
            var pos = Floats(p, "p") is { Length: >= 3 } a ? new Vector3(a[0], a[1], a[2]) : Vector3.Zero;
            plugs.Add(new FxPlugDef(fx, Int(p, "bone", NoBone), pos, scale > MinPlugScale ? scale : 1f,
                Vec3(p, "dir", Vector3.Zero)));
        }
        return plugs.ToArray();
    }

    private static FxPartDef Part(JsonElement p, int index)
    {
        bool flat = Bool(p, "flat");
        string type = Str(p, "type") ?? "";
        var part = new FxPartDef
        {
            Index = index,
            Kind = type switch
            {
                "Particles" => FxPartKind.Particles,
                "BillBoard" or "BottomBoard" => flat ? FxPartKind.Ground : FxPartKind.Billboard,
                "Mesh" => FxPartKind.Mesh,
                _ => FxPartKind.Unknown,
            },
            SrcBlend = Int(p, "srcBlend", FxPartDef.DefaultSrcBlend),
            DestBlend = Int(p, "destBlend", FxPartDef.DefaultDestBlend),
            RenderFlags = Int(p, RenderFlagsKey, FxPartDef.DefaultRenderFlags),
            HasRenderFlags = p.TryGetProperty(RenderFlagsKey, out var flags) && flags.ValueKind == JsonValueKind.Number,
            Textures = Strings(p, "tex"),
            FrameCount = Mathf.Max(1, Int(p, "frameCount", 1)),
            TexFps = Real(p, "texFPS"),
            Life = Real(p, "life"),
            FadeIn = Real(p, "fadeIn"),
            FadeOut = Real(p, "fadeOut"),
            HideTime = Real(p, "hideTime"),
            ShowTime = Real(p, "showTime"),
            StartTime = Real(p, "startTime"),
            InitPos = Vec3(p, "initPos", Vector3.Zero),
            InitVel = Vec3(p, "initVel", Vector3.Zero),
            Accel = Vec3(p, "accel", Vector3.Zero),
            RotVel = Vec3(p, "rotVel", Vector3.Zero),
            Rot = Vec3(p, "rot", Vector3.Zero),

            NumParticles = Mathf.Max(1, Int(p, "numParticles", FxPartDef.DefaultParticlePool)),
            NumCreate = Mathf.Max(1, Int(p, "numCreate", 1)),
            SizeMin = Real(p, "sizeMin", 1f),
            SizeMax = Real(p, "sizeMax", 1f),
            SizeOffset = Real(p, "sizeOffset"),
            LifeMin = Real(p, "lifeMin"),
            LifeMax = Real(p, "lifeMax", 1f),
            EmitInterval = Real(p, "emitInterval"),
            Spread = Real(p, "spread"),
            Speed = Real(p, "speed"),
            RollRate = Real(p, "rollRate"),
            OrbitRate = -Real(p, "ptRotVel"),
            Gather = Int(p, "emitType", 0) == GatherEmitType,
            GatherPoint = Vec3(p, "gatherPoint", Vector3.Zero),
            EmitBoxCentre = Vec3(p, "emitBoxCentre", Vector3.Zero),
            EmitBoxExtent = Vec3(p, "emitBoxExtent", Vector3.Zero),
            EmitDir = Vec3(p, "emitDir", Vector3.Zero),
            Gravity = Vec3(p, "gravity", Vector3.Zero),
            SizeVel = Vec2(p, "sizeVel", Vector2.Zero),
            VelAlign = Bool(p, "velAlign"),
            RotAbs = Bool(p, "rotAbs"),
            ColorLut = ColorRamp(p, "colorLUT"),
            EmitterRef = Str(p, "emitterRef"),
            EmitCentre = Floats(p, "emitCentre") is { Length: 3 } c ? new Vector3(c[0], c[1], c[2]) : null,
            EmitterFps = Real(p, "emitterFps", FxShapeDef.KeyRateDefault),

            SizeW = Real(p, "sizeW", 1f),
            SizeH = Real(p, "sizeH", 1f),
            Num = Mathf.Max(1, Int(p, "num", 1)),
            SizeAccel = Vec2(p, "sizeAccel", Vector2.Zero),
            AutoSpin = Bool(p, "autoSpin"),
            RotEnable = Bool(p, "rotEnable"),
            FrameWrap = Bool(p, "frameWrap"),
            MirroredQuarterUv = Bool(p, "mirroredQuarterUv"),
            Gap = Real(p, "gap"),
            Matrix = Floats(p, "matrix"),

            MeshRef = Str(p, "meshRef"),
            MeshFps = Mathf.Max(FxPartDef.Epsilon, Real(p, "meshFps", FxShapeDef.KeyRateDefault)),
            TextureLoop = Bool(p, "textureLoop"),
            ShapeLoop = Bool(p, "shapeLoop"),
            ViewFix = Bool(p, "viewFix"),
            UnitScale = Vec3(p, "unitScale", Vector3.One),
            ScaleVel = Vec3(p, "scaleVel", Vector3.Zero),
            ScaleAccel = Vec3(p, "scaleAccel", Vector3.Zero),
            TextureMoveDirection = Int(p, "textureMoveDirection", 0),
            TextureMove = Vec2(p, "textureMove", Vector2.Zero),
        };
        if (Floats(p, "atlas") is { Length: >= 2 } atlas)
        {
            part.HasAtlas = true;
            part.AtlasCols = Mathf.Max(1, (int)atlas[0]);
            part.AtlasRows = Mathf.Max(1, (int)atlas[1]);
            int cells = part.AtlasCols * part.AtlasRows;
            part.AtlasFrames = Mathf.Clamp(Int(p, "atlasFrames", cells), 1, cells);
        }
        return part;
    }

    private static FxShapeSurface? Surface(JsonElement sp)
    {
        var pos = Floats(sp, "pos") ?? System.Array.Empty<float>();
        var uv = Floats(sp, "uv") ?? System.Array.Empty<float>();
        var idx = Floats(sp, "idx") ?? System.Array.Empty<float>();
        int count = pos.Length / 3;
        if (count < 3 || idx.Length < 3 || uv.Length < count * 2) return null;
        var pivot = Vec3(sp, "pivot", Vector3.Zero);
        var surface = new FxShapeSurface
        {
            Vertices = new Vector3[count],
            Uvs = new Vector2[count],
            Indices = new int[idx.Length],
            Color = Floats(sp, "color") is { Length: 4 } c ? new Color(c[0], c[1], c[2], c[3]) : Godot.Colors.White,
        };
        for (int i = 0; i < count; i++)
        {
            surface.Vertices[i] = new Vector3(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]) + pivot;
            surface.Uvs[i] = new Vector2(uv[i * 2], uv[i * 2 + 1]);
        }
        for (int i = 0; i < idx.Length; i++) surface.Indices[i] = (int)idx[i];
        if (sp.TryGetProperty("texs", out var texs) && texs.ValueKind == JsonValueKind.Array)
            surface.Textures = Strings(sp, "texs");
        else if (Str(sp, "tex") is { } single)
            surface.Textures = new[] { single };
        return surface;
    }

    private static float Real(JsonElement o, string key, float fallback = 0f) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? (float)v.GetDouble() : fallback;

    private static int Int(JsonElement o, string key, int fallback) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? (int)v.GetDouble() : fallback;

    private static bool Bool(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;

    private static string? Str(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static float[]? Floats(JsonElement o, string key)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.Array) return null;
        var values = new float[v.GetArrayLength()];
        int i = 0;
        foreach (var e in v.EnumerateArray())
            values[i++] = e.ValueKind == JsonValueKind.Number ? (float)e.GetDouble() : 0f;
        return values;
    }

    private static string[] Strings(JsonElement o, string key)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.Array)
            return System.Array.Empty<string>();
        var values = new List<string>();
        foreach (var e in v.EnumerateArray())
            if (e.ValueKind == JsonValueKind.String && e.GetString() is { } s)
                values.Add(s);
        return values.ToArray();
    }

    private static Vector3 Vec3(JsonElement o, string key, Vector3 fallback) =>
        Floats(o, key) is { Length: 3 } a ? new Vector3(a[0], a[1], a[2]) : fallback;

    private static Vector2 Vec2(JsonElement o, string key, Vector2 fallback) =>
        Floats(o, key) is { Length: 2 } a ? new Vector2(a[0], a[1]) : fallback;

    private static Color[]? ColorRamp(JsonElement o, string key)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.Array) return null;
        var colors = new List<Color>();
        foreach (var e in v.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() < 4) continue;
            var c = new float[4];
            int i = 0;
            foreach (var channel in e.EnumerateArray())
            {
                if (i == 4) break;
                c[i++] = channel.ValueKind == JsonValueKind.Number ? (float)channel.GetDouble() : 0f;
            }
            colors.Add(new Color(c[0], c[1], c[2], c[3]));
        }
        return colors.ToArray();
    }

    private static Vector3[]? VecKeys(JsonElement o, string key)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.Array || v.GetArrayLength() == 0)
            return null;
        var keys = new Vector3[v.GetArrayLength()];
        int i = 0;
        foreach (var e in v.EnumerateArray())
        {
            var a = Values(e);
            keys[i++] = a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.Zero;
        }
        return keys;
    }

    private static Quaternion[]? QuatKeys(JsonElement o, string key)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.Array || v.GetArrayLength() == 0)
            return null;
        var keys = new Quaternion[v.GetArrayLength()];
        int i = 0;
        foreach (var e in v.EnumerateArray())
        {
            var a = Values(e);
            keys[i++] = a.Length >= 4 ? new Quaternion(a[0], a[1], a[2], a[3]).Normalized() : Quaternion.Identity;
        }
        return keys;
    }

    private static float[] Values(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Array) return System.Array.Empty<float>();
        var values = new float[e.GetArrayLength()];
        int i = 0;
        foreach (var n in e.EnumerateArray())
            values[i++] = n.ValueKind == JsonValueKind.Number ? (float)n.GetDouble() : 0f;
        return values;
    }
}
