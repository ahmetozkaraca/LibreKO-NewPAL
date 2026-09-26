using System.Collections.Generic;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private const int AreaRingPointers = 8;
    private const float AreaRingGrowRate = 60f;
    private const float AreaRingSpinDeg = 50f;
    private const float AreaRingInset = 1f;
    private const double AreaAimRepickInterval = 1.0 / 30.0;
    private const float AreaMarkerLift = 0.05f;
    private const float AreaRingMinRadius = 1f;
    private const float AreaCastRangeSlack = 1f;
    private const int AreaCastDataLength = 7;
    private const int AreaCastDataX = 0;
    private const int AreaCastDataY = 1;
    private const int AreaCastDataZ = 2;
    private const string AreaRingFx = "zone_pointer";
    private const string AreaMarkerFxKarus = "region_target_ka_wizard";
    private const string AreaMarkerFxElMorad = "region_target_el_wizard";
    private const double FieldPulseSeconds = 2.0;
    private const double TenthsPerSecond = 10.0;
    private const int NoTarget = -1;

    private sealed class AreaRing
    {
        public readonly List<Node3D> Pointers = new(AreaRingPointers);
        public Node3D? Marker;
        public Vector3 Centre;
        public float Radius;
        public float Grown;
        public float Spin;
    }

    private sealed class FieldView
    {
        public required AreaRing? Ring;
        public required int CasterId;
        public required int SkillId;
        public required double Starts;
        public required double Until;
        public double NextPulse;
    }

    private readonly List<(AreaRing Ring, double Until)> _sanctuaries = new();
    private readonly Dictionary<(int Caster, bool Burns), FieldView> _fields = new();
    private readonly List<(int Caster, bool Burns)> _endedFields = new();
    private int _areaSkillId = -1;
    private AreaRing? _areaAim;
    private Vector3 _areaAimPoint;
    private bool _areaAimValid;
    private double _areaRepickAccum;

    private bool AimingAreaSkill => _areaSkillId >= 0;

    private bool BeginAreaCast(SkillData.Skill s)
    {
        if (_self == null || _selfDead) return false;

        CancelAreaCast();
        _areaSkillId = s.Id;
        _areaRepickAccum = AreaAimRepickInterval;
        _areaAimPoint = _self.GlobalPosition;
        _areaAimValid = false;
        _areaAim = NewAreaRing(_areaAimPoint, AreaRingRadius(s), marker: true);
        UpdateAreaAim(GetViewport().GetMousePosition());
        return true;
    }

    private void CancelAreaCast()
    {
        if (_areaSkillId < 0 && _areaAim == null) return;
        _areaSkillId = -1;
        FreeAreaRing(_areaAim);
        _areaAim = null;
        _areaAimValid = false;
    }

    private void ConfirmAreaCast(Vector2 screenPosition)
    {
        var s = SkillData.Get(_areaSkillId);
        UpdateAreaAim(screenPosition);
        Vector3 impact = _areaAimPoint;
        bool valid = _areaAimValid;
        CancelAreaCast();
        if (s == null || _self == null) return;

        if (!valid) return;
        if (impact.DistanceTo(_self.GlobalPosition) > SkillCastRange(s) + AreaCastRangeSlack) return;

        SendAreaCast(s, impact);
    }

    private void SendAreaCast(SkillData.Skill s, Vector3 impact)
    {
        if (_self == null) return;
        var (koX, koZ) = WorldToKo(impact);
        var data = new short[AreaCastDataLength];
        data[AreaCastDataX] = (short)Mathf.RoundToInt(koX);
        data[AreaCastDataY] = (short)Mathf.RoundToInt(impact.Y);
        data[AreaCastDataZ] = (short)Mathf.RoundToInt(koZ);

        FaceNodeToward(_self, _self.Position, impact);
        Net.I.SendMagic(MagicSub.Casting, s.Id, -1, data);
        QueuePendingStage(s.Id, -1, s.HasFlyingStage ? PendingFlying : PendingEffecting, CastDelay(s), data);
        BeginLocalCast(s);
    }

    private static float AreaRingRadius(SkillData.Skill s) => Mathf.Max(AreaRingMinRadius, s.Radius - AreaRingInset);

    private void AreaCastTick(double delta, double now)
    {
        if (AimingAreaSkill)
        {
            if (_selfDead) CancelAreaCast();
            else
            {
                _areaRepickAccum += delta;
                if (_areaRepickAccum >= AreaAimRepickInterval)
                {
                    _areaRepickAccum = 0;
                    var viewport = GetViewport();
                    if (viewport.GuiGetHoveredControl() == null)
                        UpdateAreaAim(viewport.GetMousePosition());
                }
            }
        }

        if (_areaAim != null) AnimateAreaRing(_areaAim, delta);
        SanctuaryTick(delta, now);
        FieldTick(delta, now);
    }

    private void OnField(Net.FieldCast cast)
    {
        if (_self == null) return;
        var key = (cast.CasterId, cast.Burns);
        if (_fields.Remove(key, out var replaced)) FreeAreaRing(replaced.Ring);
        var centre = GroundPos(cast.KoX, cast.KoZ, _self.GlobalPosition.Y, 0f);
        double starts = Now() + cast.DelayTenths / TenthsPerSecond;
        _fields[key] = new FieldView
        {
            Ring = NewAreaRing(centre, Mathf.Max(AreaRingMinRadius, cast.Radius - AreaRingInset), marker: false),
            CasterId = cast.CasterId,
            SkillId = cast.SkillId,
            Starts = starts,
            Until = starts + cast.Seconds,
            NextPulse = starts + FieldPulseSeconds,
        };
    }

    private void FieldTick(double delta, double now)
    {
        if (_fields.Count == 0) return;
        _endedFields.Clear();
        foreach (var (key, view) in _fields)
        {
            if (now >= view.Until)
            {
                FreeAreaRing(view.Ring);
                _endedFields.Add(key);
                continue;
            }
            if (view.Ring != null) AnimateAreaRing(view.Ring, delta);
            if (now < view.NextPulse || view.Ring == null) continue;
            view.NextPulse = now + FieldPulseSeconds;
            if (SkillData.Get(view.SkillId)?.TargetFx is { } fx)
                EmitGroundFx(new FxCast(view.CasterId, view.SkillId, FxRelationOf(view.CasterId, NoTarget)), fx, view.Ring.Centre);
        }
        foreach (var key in _endedFields) _fields.Remove(key);
    }

    private void OnSanctuary(int casterId, int skillId, int koX, int koZ, int radius, int seconds)
    {
        if (_self == null) return;
        var centre = GroundPos(koX, koZ, _self.GlobalPosition.Y, 0f);
        if (NewAreaRing(centre, Mathf.Max(AreaRingMinRadius, radius - AreaRingInset), marker: true) is { } ring)
            _sanctuaries.Add((ring, Now() + seconds));
    }

    private void SanctuaryTick(double delta, double now)
    {
        for (int i = _sanctuaries.Count - 1; i >= 0; i--)
        {
            var (ring, until) = _sanctuaries[i];
            if (now < until)
            {
                AnimateAreaRing(ring, delta);
                continue;
            }
            FreeAreaRing(ring);
            _sanctuaries.RemoveAt(i);
        }
    }

    private void UpdateAreaAim(Vector2 screenPosition)
    {
        if (!AimingAreaSkill) return;
        if (!TryPickTerrainPoint(screenPosition, 0f, out Vector3 point)) { _areaAimValid = false; return; }
        _areaAimPoint = point;
        _areaAimValid = true;
        if (_areaAim != null) _areaAim.Centre = point;
    }

    private void AnimateAreaRing(AreaRing ring, double delta)
    {
        if (ring.Grown < ring.Radius)
            ring.Grown = Mathf.Min(ring.Radius, ring.Grown + AreaRingGrowRate * (float)delta);
        ring.Spin += Mathf.DegToRad(AreaRingSpinDeg) * (float)delta;

        if (ring.Marker != null && GodotObject.IsInstanceValid(ring.Marker))
            ring.Marker.GlobalPosition = ring.Centre + Vector3.Up * AreaMarkerLift;

        for (int i = 0; i < ring.Pointers.Count; i++)
        {
            var node = ring.Pointers[i];
            if (!GodotObject.IsInstanceValid(node)) continue;
            float angle = ring.Spin + Mathf.Tau * i / ring.Pointers.Count;
            var at = ring.Centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ring.Grown;
            node.GlobalPosition = SnapToGround(at) + Vector3.Up * AreaMarkerLift;
        }
    }

    private Vector3 SnapToGround(Vector3 world)
    {
        var (koX, koZ) = WorldToKo(world);
        return GroundPos(koX, koZ, world.Y, 0f);
    }

    private AreaRing? NewAreaRing(Vector3 centre, float radius, bool marker)
    {
        var ring = new AreaRing { Centre = centre, Radius = radius };
        for (int i = 0; i < AreaRingPointers; i++)
        {
            var node = Fx.Spawn(AreaRingFx, this, centre);
            if (node == null) break;
            node.Name = $"AreaRingPointer{i}";
            ring.Pointers.Add(node);
        }
        if (marker)
        {
            ring.Marker = Fx.Spawn(AreaMarkerFx(), this, centre + Vector3.Up * AreaMarkerLift);
            if (ring.Marker != null) ring.Marker.Name = "AreaCastMarker";
        }
        return ring.Pointers.Count > 0 || ring.Marker != null ? ring : null;
    }

    private static void FreeAreaRing(AreaRing? ring)
    {
        if (ring == null) return;
        foreach (var node in ring.Pointers)
            if (GodotObject.IsInstanceValid(node)) Fx.Recycle(node);
        ring.Pointers.Clear();
        if (ring.Marker != null && GodotObject.IsInstanceValid(ring.Marker)) Fx.Recycle(ring.Marker);
        ring.Marker = null;
    }

    private string AreaMarkerFx() =>
        _selfClass / Nations.KarusClassBase == Nations.Karus ? AreaMarkerFxKarus : AreaMarkerFxElMorad;

    private bool AreaCastPointer(InputEvent inputEvent, bool overUi)
    {
        if (!AimingAreaSkill) return false;

        if (inputEvent is InputEventMouseMotion)
            return false;

        if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left } click && !overUi)
        {
            if (click.Pressed) ConfirmAreaCast(click.Position);
            return true;
        }

        if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } && !overUi)
        {
            CancelAreaCast();
            return true;
        }

        return false;
    }
}
