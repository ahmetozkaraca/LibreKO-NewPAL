using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class ItemShineLight : OmniLight3D
{
    public const uint SceneryLayer = 1u << 18;
    private const int LitLimit = 4;
    private const float Lift = 1.6f;
    private const float Attenuation = 1.3f;
    private const float FadeBegin = 24f;
    private const float FadeLength = 10f;
    private static readonly Color Warmth = new(1f, 0.84f, 0.57f);
    private static readonly float[] RangeByLevel = { 3.5f, 5f, 6.5f, 8f };
    private static readonly float[] EnergyByLevel = { 0.7f, 1.1f, 1.6f, 2.2f };

    private static readonly List<ItemShineLight> Live = new();
    private static float[] _distances = System.Array.Empty<float>();
    private static bool[] _chosen = System.Array.Empty<bool>();
    private static double _nextPick;

    private readonly List<ItemShineDriver> _sources = new();
    private Vector3 _lastPosition = new(float.NaN, float.NaN, float.NaN);
    private float _lastRange = float.NaN, _lastEnergy = float.NaN;
    private ItemShineDriver? _strongest;
    private float _visibility;
    private bool _lit;
    private bool _shown;
    private bool _forcedFar;

    public static void Refresh(Node3D body)
    {
        ItemShineLight? light = null;
        foreach (var child in body.GetChildren())
            if (child is ItemShineLight existing) { light = existing; break; }
        var sources = new List<ItemShineDriver>();
        Collect(body, sources);
        if (sources.Count == 0)
        {
            if (light != null) { body.RemoveChild(light); light.QueueFree(); }
            return;
        }
        if (light == null)
        {
            FxSystem.Ensure();
            light = new ItemShineLight
            {
                Name = "equipment_light",
                TopLevel = true,
                LightColor = Warmth,
                LightSpecular = 0f,
                LightCullMask = SceneryLayer,
                ShadowEnabled = false,
                OmniAttenuation = Attenuation,
                DistanceFadeEnabled = true,
                DistanceFadeBegin = FadeBegin,
                DistanceFadeLength = FadeLength,
                Visible = false,
            };
            body.AddChild(light);
            _nextPick = 0;
        }
        light._sources.Clear();
        light._sources.AddRange(sources);
    }

    private static void Collect(Node node, List<ItemShineDriver> sources)
    {
        if (node is FxInstance or FxWeaponGlow) return;
        if (node is ItemShineDriver shine && shine.Level > 0) sources.Add(shine);
        foreach (var child in node.GetChildren()) Collect(child, sources);
    }

    public static void MarkScenery(Node node)
    {
        if (node is VisualInstance3D visual) visual.Layers |= SceneryLayer;
        foreach (var child in node.GetChildren()) MarkScenery(child);
    }

    public void SetDetail(bool near)
    {
        _forcedFar = !near;
        _nextPick = 0;
    }

    public override void _EnterTree()
    {
        Live.Add(this);
        _nextPick = 0;
    }

    public override void _ExitTree() => Live.Remove(this);

    internal static void TickAll(double now)
    {
        if (Live.Count == 0) return;
        if (now >= _nextPick)
        {
            _nextPick = now + FxSystem.DetailInterval;
            Pick();
        }
        foreach (var light in Live)
            if (light._lit && light._shown) light.Pulse(now);
    }

    private static void Pick()
    {
        if (_distances.Length < Live.Count)
        {
            _distances = new float[Live.Count * 2];
            _chosen = new bool[Live.Count * 2];
        }
        for (int i = 0; i < Live.Count; i++)
        {
            var light = Live[i];
            var body = light.GetParentOrNull<Node3D>();
            _distances[i] = light._forcedFar || body == null || !body.IsVisibleInTree() ? float.PositiveInfinity
                : body == FxSystem.LocalBody || !FxSystem.InMainView(body) ? -1f
                : FxSystem.HasCamera ? body.GlobalPosition.DistanceSquaredTo(FxSystem.CameraPosition)
                : 0f;
        }
        var chosen = _chosen.AsSpan(0, Live.Count);
        FxNearest.Select(_distances.AsSpan(0, Live.Count), LitLimit, float.PositiveInfinity, chosen);
        for (int i = 0; i < Live.Count; i++)
        {
            var light = Live[i];
            light._lit = chosen[i];
            if (light._lit) light.Evaluate();
            else light.SetShown(false);
        }
    }

    private void SetShown(bool shown)
    {
        if (_shown == shown) return;
        _shown = shown;
        Visible = shown;
    }

    private void Evaluate()
    {
        _strongest = null;
        _visibility = 0f;
        foreach (var source in _sources)
        {
            if (!IsInstanceValid(source) || source.IsQueuedForDeletion()
                || source.GetParent() is not MeshInstance3D mesh || !mesh.IsVisibleInTree()) continue;
            float alpha = 1f - mesh.Transparency;
            if (alpha <= 0f) continue;
            if (_strongest == null || source.Level > _strongest.Level
                || (source.Level == _strongest.Level && source.PartIndex < _strongest.PartIndex))
            {
                _strongest = source;
                _visibility = alpha;
            }
        }
        bool visible = _strongest != null && GetParent() is Node3D body && body.IsVisibleInTree();
        SetShown(visible);
        if (!visible) return;
        float range = RangeByLevel[LevelIndex];
        if (_lastRange != range) { OmniRange = range; _lastRange = range; }
    }

    private int LevelIndex => Mathf.Clamp(_strongest?.Level ?? 1, 1, ItemShine.MaxLevel) - 1;

    private void Pulse(double seconds)
    {
        if (_strongest == null || GetParent() is not Node3D body) return;
        Vector3 position = body.GlobalPosition + Vector3.Up * Lift;
        if (_lastPosition != position) { GlobalPosition = position; _lastPosition = position; }
        int level = _strongest.Level;
        float pulse = ItemShine.Envelope(level, seconds, _strongest.PartIndex) / ItemShine.PeakFor(level);
        float energy = _visibility * pulse * EnergyByLevel[LevelIndex];
        if (_lastEnergy != energy) { LightEnergy = energy; _lastEnergy = energy; }
    }
}
