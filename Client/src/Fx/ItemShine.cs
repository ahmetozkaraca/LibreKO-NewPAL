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
    internal const float DefaultAlphaCutoff = 0.01f;
    private const int PruneAbove = 512;

    private const string MetaName = "gko_shine";
    private const string ShaderPath = "res://shaders/fx/item_shine.gdshader";
    private const string DriverName = "shine";

    private static readonly float[] PeakByLevel = { 0.45f, 0.60f, 0.78f, 1.0f };
    private static readonly bool[] PulsesByLevel = { true, true, true, false };
    private static readonly float[] BlinkFloorByLevel = { 0.55f, 0.30f, 0.02f, 0f };
    private static readonly float[] BlinkRateByLevel = { 0.62f, 0.85f, 1.25f, 1f };
    private static readonly float[] StrengthByLevel = { 0.7f, 1.25f, 2.2f, 3.6f };

    private static readonly int[] UpgradeLevelFloors = { 7, 8, 9, 10 };
    private static readonly int[] ReverseLevelFloors = { 1, 5, 11, 21 };

    private static readonly Dictionary<(ulong Source, int Level, int Part), StandardMaterial3D> Shared = new();
    private static readonly List<(ulong Source, int Level, int Part)> Stale = new();
    private static Shader? _shineShader;
    private static StringName? _metaKey;

    private static StringName MetaKey => _metaKey ??= MetaName;

    public static int LevelFor(int itemId)
    {
        if (itemId <= 0) return 0;
        int plus = ItemData.UpgradeLevel(itemId);
        return ItemData.ExtFor(itemId) is { MagicOrRare: ItemData.Rarity.Reverse or ItemData.Rarity.ReverseUnique }
            ? LevelForReversePlus(plus)
            : LevelForPlus(plus);
    }

    public static int LevelForPlus(int plus) => LevelFrom(plus, UpgradeLevelFloors);

    public static int LevelForReversePlus(int plus) => LevelFrom(plus, ReverseLevelFloors);

    private static int LevelFrom(int plus, int[] floors)
    {
        int level = 0;
        while (level < floors.Length && plus >= floors[level]) level++;
        return level;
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

    internal static void PackShine(int level, int partIndex, out Vector4 strength, out Vector4 timing)
    {
        int tier = Mathf.Clamp(level, 1, MaxLevel) - 1;
        strength = new Vector4(StrengthByLevel[tier], PeakByLevel[tier], BlinkRateByLevel[tier],
            Mathf.Max(FloorValue, BlinkFloorByLevel[tier]));
        timing = new Vector4(PulsesByLevel[tier] ? 1f : 0f, partIndex * PhaseStepSeconds, 0f, 0f);
    }

    internal static void ApplyTiming(ShaderMaterial shine)
    {
        shine.SetShaderParameter("pulse_top", PeakValue);
        shine.SetShaderParameter("rise_seconds", RiseSeconds);
        shine.SetShaderParameter("hold_seconds", HoldHighSeconds);
        shine.SetShaderParameter("fall_seconds", FallSeconds);
        shine.SetShaderParameter("cycle_seconds", CycleSeconds);
    }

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
        PackShine(level, partIndex, out var strength, out var timing);
        float rate = strength.Z;
        var mat = (StandardMaterial3D)src.Duplicate();
        var shine = new ShaderMaterial { Shader = ShineShader, NextPass = mat.NextPass };
        shine.SetShaderParameter("albedo_texture", src.AlbedoTexture);
        shine.SetShaderParameter("albedo_color", src.AlbedoColor);
        shine.SetShaderParameter("uv_scale", src.Uv1Scale);
        shine.SetShaderParameter("uv_offset", src.Uv1Offset);
        shine.SetShaderParameter("use_texture", src.AlbedoTexture != null);
        shine.SetShaderParameter("use_alpha", src.Transparency != BaseMaterial3D.TransparencyEnum.Disabled);
        shine.SetShaderParameter("alpha_cutoff", src.Transparency == BaseMaterial3D.TransparencyEnum.AlphaScissor
            ? src.AlphaScissorThreshold : DefaultAlphaCutoff);
        shine.SetShaderParameter("level_strength", strength.X * strength.Y);
        shine.SetShaderParameter("pulses", timing.X > 0f);
        shine.SetShaderParameter("pulse_floor", strength.W);
        shine.SetShaderParameter("pulse_rise", RiseSeconds / rate);
        shine.SetShaderParameter("pulse_hold", HoldHighSeconds / rate);
        shine.SetShaderParameter("pulse_fall", FallSeconds / rate);
        shine.SetShaderParameter("pulse_cycle", CycleSeconds / rate);
        shine.SetShaderParameter("pulse_phase", timing.Y);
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
