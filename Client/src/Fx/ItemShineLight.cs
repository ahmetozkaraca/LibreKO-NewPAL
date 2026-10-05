using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class ItemShineLight : OmniLight3D, IFxCapped
{
    public const uint SceneryLayer = 1u << 18;
    private const int LitLimit = 4;
    private const float Lift = 1.6f;
    private const float Attenuation = 1.3f;
    private const float FadeBegin = 24f;
    private const float FadeLength = 10f;
    private const string LightName = "equipment_light";
    private static readonly Color Warmth = new(1f, 0.84f, 0.57f);
    private static readonly float[] RangeByLevel = { 3.5f, 5f, 6.5f, 8f };
    private static readonly float[] EnergyByLevel = { 0.7f, 1.1f, 1.6f, 2.2f };

    private static readonly List<ItemShineLight> Live = new();
    private static readonly FxCapList Cap = new();

    private readonly List<ItemShineDriver> _sources = new();
    private Vector3 _lastPosition = new(float.NaN, float.NaN, float.NaN);
    private float _lastRange = float.NaN, _lastEnergy = float.NaN;
    private ItemShineDriver? _strongest;
    private float _visibility;
    private bool _lit;
    private bool _shown;
    private bool _forcedFar;
    private bool _bodyVisible = true;
    private bool _capForced;
    private int _capSlot = -1;
    private Node3D? _body;

    int IFxCapped.CapSlot { get => _capSlot; set => _capSlot = value; }
    Vector3 IFxCapped.CapPosition => IsInstanceValid(_body) ? FxFollow.Global(_body!).Origin : Vector3.Zero;
    bool IFxCapped.CapForced => _capForced;
    bool IFxCapped.CapExcluded => _forcedFar || !_bodyVisible || !IsInstanceValid(_body);

    public static void Refresh(Node3D body, bool shadow = false)
    {
        ItemShineLight? light = null;
        foreach (var child in body.Kids())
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
                Name = LightName,
                TopLevel = true,
                LightColor = Warmth,
                LightSpecular = 0f,
                LightCullMask = SceneryLayer,
                ShadowCasterMask = SceneryLayer,
                OmniAttenuation = Attenuation,
                DistanceFadeEnabled = true,
                DistanceFadeBegin = FadeBegin,
                DistanceFadeLength = FadeLength,
                Visible = false,
            };
            body.AddChild(light);
        }
        light.ShadowEnabled = shadow && Config.Shadows;
        light._sources.Clear();
        light._sources.AddRange(sources);
    }

    private static void Collect(Node node, List<ItemShineDriver> sources)
    {
        if (node is FxInstance or FxWeaponGlow) return;
        if (node is ItemShineDriver shine && shine.Level > 0) sources.Add(shine);
        foreach (var child in node.Kids()) Collect(child, sources);
    }

    public static void MarkScenery(Node node)
    {
        if (node is VisualInstance3D visual) visual.Layers |= SceneryLayer;
        foreach (var child in node.Kids()) MarkScenery(child);
    }

    public void SetDetail(bool near) => _forcedFar = !near;

    void IFxCapped.SetCapAllowed(bool allowed) => _lit = allowed;

    public override void _EnterTree()
    {
        _body = GetParentOrNull<Node3D>();
        _capForced = _body == null || _body == FxSystem.LocalBody || !FxSystem.InMainView(_body);
        _bodyVisible = _body != null && _body.IsVisibleInTree();
        Live.Add(this);
        Cap.Add(this);
    }

    public override void _ExitTree()
    {
        Live.Remove(this);
        Cap.Remove(this);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged && IsInstanceValid(_body)) _bodyVisible = _body!.IsVisibleInTree();
    }

    internal static void Select(Vector3 eye)
    {
        if (Live.Count == 0) return;
        Cap.Select(eye, Mathf.Min(LitLimit, Config.ShineLightBudget), float.PositiveInfinity);
        foreach (var light in Live)
            if (light._lit) light.Evaluate();
            else light.SetShown(false);
    }

    internal static void TickAll(double now)
    {
        foreach (var light in Live)
            if (light._lit && light._shown) light.Pulse(now);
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
                || source.GetParent() is not MeshInstance3D part) continue;
            var shown = CharacterMerge.ShownAs(part);
            if (!shown.IsVisibleInTree()) continue;
            float alpha = 1f - shown.Transparency;
            if (alpha <= 0f) continue;
            if (_strongest == null || source.Level > _strongest.Level
                || (source.Level == _strongest.Level && source.PartIndex < _strongest.PartIndex))
            {
                _strongest = source;
                _visibility = alpha;
            }
        }
        bool visible = _strongest != null && _bodyVisible;
        SetShown(visible);
        if (!visible) return;
        float range = RangeByLevel[LevelIndex];
        if (_lastRange != range) { OmniRange = range; _lastRange = range; }
    }

    private int LevelIndex => Mathf.Clamp(_strongest?.Level ?? 1, 1, ItemShine.MaxLevel) - 1;

    private void Pulse(double seconds)
    {
        if (_strongest == null || !IsInstanceValid(_body)) return;
        Vector3 position = FxFollow.Global(_body!).Origin + Vector3.Up * Lift;
        if (_lastPosition != position) { GlobalPosition = position; _lastPosition = position; }
        int level = _strongest.Level;
        float pulse = ItemShine.Envelope(level, seconds, _strongest.PartIndex) / ItemShine.PeakFor(level);
        float energy = _visibility * pulse * EnergyByLevel[LevelIndex];
        if (_lastEnergy != energy) { LightEnergy = energy; _lastEnergy = energy; }
    }
}
