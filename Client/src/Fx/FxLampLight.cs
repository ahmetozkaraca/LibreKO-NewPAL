using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class FxLampLight : OmniLight3D, IFxCapped
{
    private const float BaseEnergy = 4.0f;
    private const float RangeScale = 0.9f;
    private const string LightName = "LampLight";
    private const float LampRange = 20f;
    private const float LampAttenuation = 1.0f;
    private const float LampSpecular = 0.25f;
    private const float FlickerAmount = 0.06f;
    private const float FlickerSpeed = 7.0f;
    private const float FlickerBeatRatio = 2.3f;
    private const float FlickerBeatMix = 0.4f;
    private const float FlickerBeatPhase = 1.7f;
    private const int FlickerGroups = 4;
    private const int LitLimit = 20;
    private const float FadeBegin = 35f;
    private const float FadeLength = 10f;
    private const float MinScale = 0.001f;
    private const float FadeSeconds = 0.4f;

    private static readonly Dictionary<string, Color> Lamps = new()
    {
        ["20060222_mora_light_01"] = new Color(1.000f, 0.786f, 0.526f),
        ["20060222_mora_light_02"] = new Color(1.000f, 0.873f, 0.742f),
        ["20060222_mora_light_03"] = new Color(1.000f, 0.763f, 0.510f),
        ["070707_itemzone_2007_bill_fx_c01"] = new Color(1.000f, 0.690f, 0.401f),
    };

    private static readonly List<FxLampLight> Live = new();
    private static readonly float[] Flicker = new float[FlickerGroups];
    private static readonly FxCapList Cap = new();
    private static double _lastTick = double.NaN;

    private Node3D _fx = null!;
    private Vector3 _at;
    private int _group;
    private bool _lit;
    private bool _fxVisible;
    private float _weight;
    private float _lastEnergy = float.NaN;
    private int _capSlot = -1;

    int IFxCapped.CapSlot { get => _capSlot; set => _capSlot = value; }
    Vector3 IFxCapped.CapPosition => _at;
    bool IFxCapped.CapForced => false;
    bool IFxCapped.CapExcluded => !_fxVisible || !IsInstanceValid(_fx);

    internal static int Lit { get; private set; }

    public static bool Attach(Node3D fx, string fxName)
    {
        if (!Lamps.TryGetValue(fxName, out var warm)) return false;
        FxSystem.Ensure();
        float scaleComp = 1f / Mathf.Max(fx.Scale.X, MinScale);
        fx.AddChild(new FxLampLight
        {
            Name = LightName,
            LightColor = warm,
            LightEnergy = 0f,
            OmniAttenuation = LampAttenuation,
            OmniRange = LampRange * RangeScale * scaleComp,
            LightSpecular = LampSpecular,
            ShadowEnabled = false,
            DistanceFadeEnabled = true,
            DistanceFadeBegin = FadeBegin,
            DistanceFadeLength = FadeLength,
            Visible = false,
            _fx = fx,
            _group = (int)(GD.Randi() % FlickerGroups),
        });
        return true;
    }

    public override void _EnterTree()
    {
        _at = GlobalPosition;
        _fxVisible = _fx.IsVisibleInTree();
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
        if (what == NotificationVisibilityChanged && IsInstanceValid(_fx)) _fxVisible = _fx.IsVisibleInTree();
    }

    void IFxCapped.SetCapAllowed(bool allowed)
    {
        if (_lit == allowed) return;
        _lit = allowed;
        if (allowed) Visible = true;
    }

    internal static void Rank(Vector3 eye)
    {
        if (Live.Count == 0)
        {
            Lit = 0;
            return;
        }
        float reach = FadeBegin + FadeLength;
        Cap.Select(eye, Perf.SkipLamps ? 0 : Mathf.Min(LitLimit, Config.LampLightBudget), reach);
        int lit = 0;
        foreach (var lamp in Live)
            if (lamp._lit) lit++;
        Lit = lit;
    }

    internal static void TickAll(double now)
    {
        float step = double.IsNaN(_lastTick) ? 0f : (float)(now - _lastTick) / FadeSeconds;
        _lastTick = now;
        if (Live.Count == 0) return;
        float t = (float)now;
        for (int g = 0; g < FlickerGroups; g++)
        {
            float phase = g * Mathf.Tau / FlickerGroups;
            Flicker[g] = 1f + FlickerAmount * (
                Mathf.Sin(t * FlickerSpeed + phase) * (1f - FlickerBeatMix) +
                Mathf.Sin(t * FlickerSpeed * FlickerBeatRatio + phase * FlickerBeatPhase) * FlickerBeatMix);
        }
        foreach (var lamp in Live)
        {
            if (!lamp._lit && lamp._weight <= 0f) continue;
            lamp._weight = Mathf.MoveToward(lamp._weight, lamp._lit ? 1f : 0f, step);
            if (lamp._weight <= 0f) lamp.Visible = false;
            float energy = BaseEnergy * Flicker[lamp._group] * lamp._weight;
            if (energy == lamp._lastEnergy) continue;
            lamp._lastEnergy = energy;
            lamp.LightEnergy = energy;
        }
    }
}
