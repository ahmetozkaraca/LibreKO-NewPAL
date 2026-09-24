using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class FxLampLight : OmniLight3D
{
    public static float BaseEnergy = 4.0f;
    public static float RangeScale = 0.9f;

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

    private static readonly Dictionary<string, Color> Lamps = new()
    {
        ["20060222_mora_light_01"] = new Color(1.000f, 0.786f, 0.526f),
        ["20060222_mora_light_02"] = new Color(1.000f, 0.873f, 0.742f),
        ["20060222_mora_light_03"] = new Color(1.000f, 0.763f, 0.510f),
        ["070707_itemzone_2007_bill_fx_c01"] = new Color(1.000f, 0.690f, 0.401f),
    };

    private static readonly List<FxLampLight> Live = new();
    private static readonly float[] Flicker = new float[FlickerGroups];
    private static float[] _distances = System.Array.Empty<float>();
    private static bool[] _chosen = System.Array.Empty<bool>();
    private static double _nextPick;

    private Node3D _fx = null!;
    private Vector3 _at;
    private int _group;
    private bool _lit;
    private float _lastEnergy = float.NaN;

    public static bool Attach(Node3D fx, string fxName)
    {
        if (!Lamps.TryGetValue(fxName, out var warm)) return false;
        FxSystem.Ensure();
        float scaleComp = 1f / Mathf.Max(fx.Scale.X, MinScale);
        fx.AddChild(new FxLampLight
        {
            Name = "LampLight",
            LightColor = warm,
            LightEnergy = BaseEnergy,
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
            if (!lamp._lit) continue;
            float energy = BaseEnergy * Flicker[lamp._group];
            if (energy == lamp._lastEnergy) continue;
            lamp._lastEnergy = energy;
            lamp.LightEnergy = energy;
        }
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
            var lamp = Live[i];
            _distances[i] = FxSystem.HasCamera && IsInstanceValid(lamp._fx) && lamp._fx.IsVisibleInTree()
                ? lamp._at.DistanceSquaredTo(FxSystem.CameraPosition)
                : float.PositiveInfinity;
        }
        float reach = FadeBegin + FadeLength;
        var chosen = _chosen.AsSpan(0, Live.Count);
        FxNearest.Select(_distances.AsSpan(0, Live.Count), LitLimit, reach * reach, chosen);
        for (int i = 0; i < Live.Count; i++)
        {
            var lamp = Live[i];
            if (lamp._lit == chosen[i]) continue;
            lamp._lit = chosen[i];
            lamp.Visible = lamp._lit;
        }
    }
}
