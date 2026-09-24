using Godot;
using System.Collections.Generic;

namespace LibreKO;

public static class ItemShine
{
    public const int MaxLevel = 4;
    public static bool Verbose = false;

    private const float RiseSeconds = 1.4f;
    private const float HoldHighSeconds = 2.1f;
    private const float FallSeconds = 1.75f;
    private const float HoldLowSeconds = 0.35f;
    private const float CycleSeconds = RiseSeconds + HoldHighSeconds + FallSeconds + HoldLowSeconds;
    private const float FloorValue = 0.0055f;
    private const float PeakValue = 1.0f;
    private const float PhaseStepSeconds = 0.6f;
    private const float UnscissoredCutoff = 0.01f;
    private const int PruneAbove = 512;

    private const string MetaKey = "gko_shine";

    private static readonly float[] PeakByLevel = { 0.45f, 0.60f, 0.78f, 1.0f };
    private static readonly bool[] PulsesByLevel = { true, true, true, false };
    private static readonly float[] BlinkFloorByLevel = { 0.55f, 0.30f, 0.02f, 0f };
    private static readonly float[] BlinkRateByLevel = { 0.62f, 0.85f, 1.25f, 1f };
    private static readonly float[] StrengthByLevel = { 0.7f, 1.25f, 2.2f, 3.6f };

    private static readonly Dictionary<(ulong Source, int Level, int Part), StandardMaterial3D> Shared = new();
    private static readonly List<(ulong Source, int Level, int Part)> Stale = new();
    private static Dictionary<int, Dictionary<int, int>>? _cats;
    private static Shader? _shineShader;

    private static void Load()
    {
        _cats = new Dictionary<int, Dictionary<int, int>>();

        const string path = "res://assets/items/shine.json";
        using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (f == null)
        {
            GD.PushWarning($"[itemshine] cannot open {path} (err {Godot.FileAccess.GetOpenError()})"
                           + " - run: python tools/bake_item_shine.py");
            return;
        }
        if (Json.ParseString(f.GetAsText()).AsGodotDictionary() is not { } root
            || !root.TryGetValue("cats", out var cs) || cs.AsGodotDictionary() is not { } csd)
        {
            GD.PushWarning($"[itemshine] {path} is not a valid shine table");
            return;
        }

        foreach (var key in csd.Keys)
        {
            if (!int.TryParse(key.AsString(), out int cat) || csd[key].AsGodotDictionary() is not { } extd)
                continue;
            var map = new Dictionary<int, int>();
            foreach (var e in extd.Keys)
                if (int.TryParse(e.AsString(), out int ext))
                    map[ext] = extd[e].AsInt32();
            _cats[cat] = map;
        }
    }

    public static int LevelFor(int itemId)
    {
        if (itemId <= 0) return 0;
        if (_cats == null) Load();
        if (_cats == null || _cats.Count == 0) return 0;
        int baseId = itemId / 1000 * 1000;
        if (ItemData.Get(baseId) is not { } item) return 0;
        return _cats.TryGetValue(item.Cat, out var map) && map.TryGetValue(itemId - baseId, out int level)
            ? level
            : 0;
    }

    public static float Envelope(int level, double now, int partIndex)
    {
        if (level <= 0) return 0f;
        int i = Mathf.Clamp(level, 1, MaxLevel) - 1;
        float peak = PeakByLevel[i];
        if (!PulsesByLevel[i]) return peak;

        float rate = BlinkRateByLevel[i];
        float floor = Mathf.Max(FloorValue, BlinkFloorByLevel[i]);
        float cycle = CycleSeconds / rate;
        float rise = RiseSeconds / rate, hold = HoldHighSeconds / rate, fall = FallSeconds / rate;

        double t = Mathf.PosMod((float)now + partIndex * PhaseStepSeconds, cycle);
        float v;
        if (t < rise)
            v = Mathf.Lerp(floor, PeakValue, (float)(t / rise));
        else if (t < rise + hold)
            v = PeakValue;
        else if (t < rise + hold + fall)
            v = Mathf.Lerp(PeakValue, floor, (float)((t - rise - hold) / fall));
        else
            v = floor;
        return v * peak;
    }

    internal static float PeakFor(int level) => PeakByLevel[Mathf.Clamp(level, 1, MaxLevel) - 1];

    public static void Apply(Node? root, int itemId, int partIndex)
    {
        if (root == null)
        {
            if (Verbose) GD.Print($"[itemshine] item={itemId} part={partIndex}: NO NODE");
            return;
        }
        int meshes = 0, shined = 0;
        foreach (var mesh in Meshes(root))
        {
            meshes++;
            if (ApplyTo(mesh, itemId, partIndex)) shined++;
        }
        if (Verbose && meshes != 1)
            GD.Print($"[itemshine] item={itemId} part={partIndex}: {shined}/{meshes} meshes shined");
    }

    private static IEnumerable<MeshInstance3D> Meshes(Node n)
    {
        if (n is FxInstance or FxWeaponGlow) yield break;
        if (n is MeshInstance3D mi && mi.Mesh != null) yield return mi;
        foreach (var c in n.GetChildren())
            foreach (var m in Meshes(c))
                yield return m;
    }

    private static bool ApplyTo(MeshInstance3D mesh, int itemId, int partIndex)
    {
        int level = LevelFor(itemId);
        if (level <= 0)
        {
            if (Verbose)
            {
                int baseId = itemId / 1000 * 1000;
                int cat = ItemData.Get(baseId) is { } it ? it.Cat : -1;
                GD.Print($"[itemshine] item={itemId} base={baseId} ext={itemId - baseId} cat={cat}"
                         + $" tableCats={(_cats?.Count ?? -1)} -> level 0 (no shine)");
            }
            if (mesh.GetMeta(MetaKey, false).AsBool()) Clear(mesh);
            return false;
        }
        if (Prepare(mesh, level, partIndex) == null)
        {
            if (Verbose)
                GD.Print($"[itemshine] item={itemId} level={level} but NO StandardMaterial3D on"
                         + $" '{mesh.Name}' (surfaces={mesh.Mesh?.GetSurfaceCount() ?? -1})");
            return false;
        }
        if (Verbose) GD.Print($"[itemshine] item={itemId} level={level} part={partIndex} ACTIVE on '{mesh.Name}'");
        return true;
    }

    public static void Clear(MeshInstance3D mesh)
    {
        foreach (var child in mesh.GetChildren())
            if (child is ItemShineDriver d)
            {
                d.Restore(mesh);
                mesh.RemoveChild(d);
                d.QueueFree();
            }
        if (mesh.HasMeta(MetaKey)) mesh.RemoveMeta(MetaKey);
    }

    private static ItemShineDriver? Prepare(MeshInstance3D mesh, int level, int partIndex)
    {
        foreach (var child in mesh.GetChildren())
            if (child is ItemShineDriver existing)
            {
                if (existing.SourceMesh == mesh.Mesh && existing.Level == level && existing.PartIndex == partIndex)
                    return existing;
                Clear(mesh);
                break;
            }

        if (mesh.Mesh == null) return null;
        FxSystem.Ensure();
        var driver = new ItemShineDriver { Name = "shine", SourceMesh = mesh.Mesh, Level = level, PartIndex = partIndex };
        for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            if (mesh.GetActiveMaterial(i) is not StandardMaterial3D src) continue;
            var shine = SharedSurface(src, level, partIndex);
            driver.Surfaces.Add((i, mesh.GetSurfaceOverrideMaterial(i), shine));
            mesh.SetSurfaceOverrideMaterial(i, shine);
        }
        if (driver.Surfaces.Count == 0) { driver.QueueFree(); return null; }

        mesh.SetMeta(MetaKey, true);
        mesh.AddChild(driver);
        return driver;
    }

    private static StandardMaterial3D SharedSurface(StandardMaterial3D src, int level, int partIndex)
    {
        var key = (src.GetInstanceId(), level, partIndex);
        if (Shared.TryGetValue(key, out var cached)) return cached;
        if (Shared.Count > PruneAbove) Prune();
        int i = Mathf.Clamp(level, 1, MaxLevel) - 1;
        float rate = BlinkRateByLevel[i];
        var mat = (StandardMaterial3D)src.Duplicate();
        var shine = new ShaderMaterial { Shader = ShineShader, NextPass = mat.NextPass };
        shine.SetShaderParameter("albedo_texture", src.AlbedoTexture);
        shine.SetShaderParameter("albedo_color", src.AlbedoColor);
        shine.SetShaderParameter("uv_scale", src.Uv1Scale);
        shine.SetShaderParameter("uv_offset", src.Uv1Offset);
        shine.SetShaderParameter("use_texture", src.AlbedoTexture != null);
        shine.SetShaderParameter("use_alpha", src.Transparency != BaseMaterial3D.TransparencyEnum.Disabled);
        shine.SetShaderParameter("alpha_cutoff", src.Transparency == BaseMaterial3D.TransparencyEnum.AlphaScissor
            ? src.AlphaScissorThreshold : UnscissoredCutoff);
        shine.SetShaderParameter("level_strength", StrengthByLevel[i] * PeakByLevel[i]);
        shine.SetShaderParameter("pulses", PulsesByLevel[i]);
        shine.SetShaderParameter("pulse_floor", Mathf.Max(FloorValue, BlinkFloorByLevel[i]));
        shine.SetShaderParameter("pulse_rise", RiseSeconds / rate);
        shine.SetShaderParameter("pulse_hold", HoldHighSeconds / rate);
        shine.SetShaderParameter("pulse_fall", FallSeconds / rate);
        shine.SetShaderParameter("pulse_cycle", CycleSeconds / rate);
        shine.SetShaderParameter("pulse_phase", partIndex * PhaseStepSeconds);
        mat.NextPass = shine;
        Shared[key] = mat;
        return mat;
    }

    private static void Prune()
    {
        Stale.Clear();
        foreach (var key in Shared.Keys)
            if (GodotObject.InstanceFromId(key.Source) == null) Stale.Add(key);
        foreach (var key in Stale) Shared.Remove(key);
    }

    private static Shader ShineShader
    {
        get
        {
            if (_shineShader != null) return _shineShader;
            FxClock.Register();
            return _shineShader = new Shader { Code = ShineCode };
        }
    }

    private const string ShineCode = """
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

global uniform float fx_time;
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 albedo_color : source_color = vec4(1.0);
uniform vec3 uv_scale = vec3(1.0);
uniform vec3 uv_offset = vec3(0.0);
uniform bool use_texture = false;
uniform bool use_alpha = false;
uniform float alpha_cutoff = 0.01;
uniform float level_strength;
uniform bool pulses;
uniform float pulse_floor;
uniform float pulse_rise;
uniform float pulse_hold;
uniform float pulse_fall;
uniform float pulse_cycle = 1.0;
uniform float pulse_phase;

varying vec3 surface_position;
varying flat float strength;

float pulse() {
    if (!pulses) return 1.0;
    float t = mod(fx_time + pulse_phase, pulse_cycle);
    if (t < pulse_rise) return mix(pulse_floor, 1.0, t / pulse_rise);
    if (t < pulse_rise + pulse_hold) return 1.0;
    if (t < pulse_rise + pulse_hold + pulse_fall) return mix(1.0, pulse_floor, (t - pulse_rise - pulse_hold) / pulse_fall);
    return pulse_floor;
}

void vertex() {
    surface_position = VERTEX;
    strength = level_strength * pulse();
}

void fragment() {
    float fade = ALPHA;
    vec2 uv = UV * uv_scale.xy + uv_offset.xy;
    vec4 texel = albedo_color;
    if (use_texture) texel *= texture(albedo_texture, uv);
    float coverage = use_alpha ? texel.a * step(alpha_cutoff, texel.a) : 1.0;

    float rim = pow(1.0 - abs(dot(normalize(NORMAL), normalize(VIEW))), 2.8);
    float edge = 0.0;
    float halo = 0.0;
    if (use_texture && use_alpha) {
        vec2 size = vec2(textureSize(albedo_texture, 0));
        float footprint = max(length(dFdx(uv) * size), length(dFdy(uv) * size));
        float soft_alpha = textureLod(albedo_texture, uv, max(3.0, log2(max(footprint, 1.0)) + 1.5)).a;
        edge = max(0.0, coverage - soft_alpha);
        halo = max(0.0, soft_alpha - coverage);
        rim *= 0.5;
    }
    if (coverage + halo < 0.005) discard;
    float detail = smoothstep(0.08, 0.65, dot(texel.rgb, vec3(0.2126, 0.7152, 0.0722)));
    float flow = sin(surface_position.y * 13.0 - TIME * 1.8
        + sin(surface_position.x * 8.0 + surface_position.z * 6.0 + TIME * 0.7) * 1.6);
    float filament = pow(max(flow, 0.0), 18.0);
    float glint = 0.9 + 0.1 * sin(TIME * 1.4 + surface_position.y * 3.0);
    float energy = ((rim * (0.6 + filament * 0.3) + detail * (0.055 + filament * 0.2)) * coverage
        + edge * (1.1 + filament * 0.6) + halo * 0.7) * strength * fade;
    vec3 gold = mix(vec3(1.0, 0.65, 0.28), vec3(1.0, 0.94, 0.78), smoothstep(0.2, 1.2, energy));
    ALBEDO = gold * energy * glint;
    ALPHA = 1.0;
}
""";
}

public partial class ItemShineDriver : Node
{
    private static readonly List<ItemShineDriver> Live = new();

    public readonly List<(int Index, Material? Original, StandardMaterial3D Shine)> Surfaces = new();
    public Mesh? SourceMesh;
    public int Level;
    public int PartIndex;
    private bool _near = true;
    private bool _forcedFar;
    private double _nextDetail;

    public void Restore(MeshInstance3D mesh)
    {
        foreach (var s in Surfaces)
            if (s.Index < mesh.GetSurfaceOverrideMaterialCount() && mesh.GetSurfaceOverrideMaterial(s.Index) == s.Shine)
                mesh.SetSurfaceOverrideMaterial(s.Index, s.Original);
        Surfaces.Clear();
    }

    public void SetDetail(bool near)
    {
        _forcedFar = !near;
        _nextDetail = 0;
    }

    public override void _EnterTree()
    {
        Live.Add(this);
        _nextDetail = FxSystem.DetailJitter();
    }

    public override void _ExitTree()
    {
        Live.Remove(this);
        if (GetParent() is MeshInstance3D mi) Restore(mi);
    }

    internal static void TickAll(double now)
    {
        foreach (var driver in Live) driver.Tick(now);
    }

    private void Tick(double now)
    {
        if (now < _nextDetail || GetParent() is not MeshInstance3D mesh) return;
        _nextDetail = now + FxSystem.DetailInterval;
        bool near = !_forcedFar && FxSystem.Near(mesh, _near);
        if (near == _near) return;
        _near = near;
        foreach (var s in Surfaces)
        {
            if (s.Index >= mesh.GetSurfaceOverrideMaterialCount()) continue;
            var current = mesh.GetSurfaceOverrideMaterial(s.Index);
            if (near && current == s.Original) mesh.SetSurfaceOverrideMaterial(s.Index, s.Shine);
            else if (!near && current == s.Shine) mesh.SetSurfaceOverrideMaterial(s.Index, s.Original);
        }
    }
}
