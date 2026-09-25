using Godot;
using System.Collections.Generic;

namespace LibreKO;

public static class ItemShine
{
    public const int MaxLevel = 4;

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

    private static readonly StringName MetaKey = "gko_shine";
    private const string ShaderPath = "res://shaders/fx/item_shine.gdshader";
    private const string TablePath = "res://assets/items/shine.json";
    private const string DriverName = "shine";
    private const int ExtensionSpan = 1000;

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

        using var f = Godot.FileAccess.Open(TablePath, Godot.FileAccess.ModeFlags.Read);
        if (f == null)
        {
            GD.PushWarning($"[itemshine] cannot open {TablePath} (err {Godot.FileAccess.GetOpenError()})"
                           + " - run: python tools/bake_item_shine.py");
            return;
        }
        if (Json.ParseString(f.GetAsText()).AsGodotDictionary() is not { } root
            || !root.TryGetValue("cats", out var cs) || cs.AsGodotDictionary() is not { } csd)
        {
            GD.PushWarning($"[itemshine] {TablePath} is not a valid shine table");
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
        int baseId = itemId / ExtensionSpan * ExtensionSpan;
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
        if (root == null) return;
        foreach (var mesh in Meshes(root)) ApplyTo(mesh, itemId, partIndex);
    }

    private static IEnumerable<MeshInstance3D> Meshes(Node n)
    {
        if (n is FxInstance or FxWeaponGlow) yield break;
        if (n is MeshInstance3D mi && mi.Mesh != null) yield return mi;
        foreach (var c in n.Kids())
            foreach (var m in Meshes(c))
                yield return m;
    }

    private static void ApplyTo(MeshInstance3D mesh, int itemId, int partIndex)
    {
        int level = LevelFor(itemId);
        if (level > 0)
        {
            Prepare(mesh, level, partIndex);
            return;
        }
        if (mesh.GetMeta(MetaKey, false).AsBool()) Clear(mesh);
    }

    public static void Clear(MeshInstance3D mesh)
    {
        foreach (var child in mesh.Kids())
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
        foreach (var child in mesh.Kids())
            if (child is ItemShineDriver existing)
            {
                if (existing.SourceMesh == mesh.Mesh && existing.Level == level && existing.PartIndex == partIndex)
                    return existing;
                Clear(mesh);
                break;
            }

        if (mesh.Mesh == null) return null;
        FxSystem.Ensure();
        var driver = new ItemShineDriver { Name = DriverName, SourceMesh = mesh.Mesh, Level = level, PartIndex = partIndex };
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

    private static Shader ShineShader => _shineShader ??= LoadShader();

    private static Shader LoadShader()
    {
        FxClock.Register();
        return ResourceLoader.Load<Shader>(ShaderPath);
    }
}
