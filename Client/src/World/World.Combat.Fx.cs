using System.Collections.Generic;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private const string PlainImpactFx = "damage0_1";
    private const float ElementImpactScale = 0.22f;
    private const float CastFxMaxLife = 8f;
    private const double SkillFxPruneInterval = 1.0;
    private const int SkillFxCastPhase = 1;
    private const int SkillFxEffectPhase = 2;
    private const int SkillFxImpactPhase = 3;
    private static readonly string[] ImpactElements = { "fire", "ice", "lighting", "poison" };

    private readonly FxImpactMerger _impactMerger = new();
    private readonly FxCastGrades _castGrades = new();
    private readonly List<(int Caster, int Skill, int Phase)> _skillFxScratch = new();
    private double _skillFxPruneAt;

    private readonly record struct FxCast(int Caster, int Skill, FxRelation Relation);

    private static string ElementImpactFx(string element) => $"{element}_sword_target0_1";

    private void SpawnHitImpact(Ent victim, Vector3 strikeDir, int weaponItemId)
    {
        Vector3 hitPoint = RandomHitPoint(victim);
        string element = WeaponElement(weaponItemId, targetEffect: true) ?? "";
        string targetFx = element.Length > 0 ? ElementImpactFx(element) : PlainImpactFx;
        var relation = StrikeRelation(victim);
        var audience = relation == FxRelation.Own ? FxAudience.Self
            : relation == FxRelation.Ally ? FxAudience.Party
            : AudienceOf(victim);
        var grade = CombatFxGrade(audience, hitPoint, targetFx, merge: true);
        var impact = Fx.Place(targetFx, this, hitPoint, oneShot: true, 1f, false, grade, budgeted: true, audience);
        if (impact != null && element.Length > 0)
            impact.Scale = Vector3.One * ElementImpactScale;
    }

    private FxRelation StrikeRelation(Ent victim)
    {
        if (SelfStriking() && _ents.TryGetValue(_strikeTargetSelf, out var mine) && mine == victim)
            return FxRelation.Own;
        if (_ents.TryGetValue(_selectedId, out var selected) && selected == victim) return FxRelation.Ally;
        foreach (var member in Net.I.Party)
            if (_ents.TryGetValue(member.CharId, out var ally) && ally == victim) return FxRelation.Ally;
        return FxRelation.Other;
    }

    private FxRelation FxRelationOf(int casterId, int targetId)
    {
        if (casterId == _myId || targetId == _myId) return FxRelation.Own;
        return IsAllyOrTarget(casterId) || IsAllyOrTarget(targetId) ? FxRelation.Ally : FxRelation.Other;
    }

    private bool IsAllyOrTarget(int id)
    {
        if (id < 0) return false;
        if (id == _selectedId) return true;
        foreach (var member in Net.I.Party)
            if (member.CharId == id) return true;
        return false;
    }

    private FxAudience AudienceOf(Ent e) =>
        !e.IsMonster && !e.IsNpc && e.Nation == Net.I.LastEnter.Nation ? FxAudience.Ally : FxAudience.Enemy;

    private FxAudience CastAudience(FxCast cast)
    {
        if (cast.Relation == FxRelation.Own) return FxAudience.Self;
        if (cast.Relation == FxRelation.Ally) return FxAudience.Party;
        return _ents.TryGetValue(cast.Caster, out var caster) ? AudienceOf(caster) : FxAudience.Enemy;
    }

    private FxGrade CombatFxGrade(FxAudience audience, Vector3 at, string fxName, bool merge) =>
        audience == FxAudience.Self ? BudgetGrade(audience, at) : Merged(BudgetGrade(audience, at), at, fxName, merge);

    private FxGrade CastFxGrade(FxCast cast, Vector3 at, string fxName, bool merge)
    {
        var audience = CastAudience(cast);
        if (audience == FxAudience.Self) return BudgetGrade(audience, at);
        double now = Now();
        if (!_castGrades.TryRecall(cast.Caster, cast.Skill, now, out var grade))
        {
            grade = BudgetGrade(audience, at);
            _castGrades.Remember(cast.Caster, cast.Skill, grade, now);
        }
        return Merged(grade, at, fxName, merge);
    }

    private FxGrade BudgetGrade(FxAudience audience, Vector3 at)
    {
        bool onScreen = _camera == null || _camera.IsPositionInFrustum(at);
        float distance = _camera == null ? 0f : _camera.GlobalPosition.DistanceTo(at);
        return FxSystem.Budget.Decide(audience, distance, onScreen, FxGrades.Setting(audience));
    }

    private FxGrade Merged(FxGrade grade, Vector3 at, string fxName, bool merge) =>
        grade != FxGrade.Skip && merge && !_impactMerger.Admit(fxName, at, Now()) ? FxGrade.Skip : grade;

    private void AddCombatWarmFx(HashSet<string> names)
    {
        names.Add(PlainImpactFx);
        foreach (var element in ImpactElements) names.Add(ElementImpactFx(element));
        SkillData.EnsureLoaded();
        foreach (var s in SkillData.ForClass(Net.I.LastEnter.Class))
            foreach (var fx in new[] { s.SelfFx1, s.SelfFx2, s.FlyingFx, s.TargetFx })
                if (fx != null) names.Add(fx);
    }

    private static Aabb EntityLocalBox(Ent e)
    {
        if (e.HitFxBox is { } cached) return cached;
        bool first = true;
        var box = new Aabb();
        var inv = EntityXform(e).AffineInverse();
        foreach (var mi in FindAll<MeshInstance3D>(e.Body))
        {
            if (mi.Mesh == null || !mi.Visible) continue;
            var b = (inv * mi.GlobalTransform) * mi.GetAabb();
            box = first ? b : box.Merge(b);
            first = false;
        }
        if (first || box.Size.Y < 0.2f)
            box = new Aabb(new Vector3(-e.Radius * 0.7f, 0.2f, -e.Radius * 0.7f),
                           new Vector3(e.Radius * 1.4f, 1.6f, e.Radius * 1.4f));
        e.HitFxBox = box;
        return box;
    }

    private Vector3 RandomHitPoint(Ent e)
    {
        var box = EntityLocalBox(e);
        var p = box.Position + new Vector3(
            box.Size.X * (0.5f + (GD.Randf() - 0.5f) * 0.55f),
            box.Size.Y * Mathf.Lerp(0.30f, 0.85f, GD.Randf()),
            box.Size.Z * (0.5f + (GD.Randf() - 0.5f) * 0.55f));
        return EntityXform(e) * p;
    }

    private void SpawnFxOn(int id, string fxName, float y)
    {
        if (FxBodyOf(id) is not { } parent) return;
        Fx.Spawn(fxName, parent, new Vector3(0, y, 0), oneShot: true);
    }

    private static float ProjectileSpeedFor(string? fxName) =>
        Mathf.Max(fxName != null ? Fx.AuthoredVelocity(fxName) : 0f, ProjectileFxSpeed);

    private double ProjectileTravelTime(int casterId, int targetId, string? fxName)
    {
        var from = WorldPosOf(casterId);
        var to = WorldPosOf(targetId);
        if (from == null || to == null) return 0.2;
        return Mathf.Clamp(from.Value.DistanceTo(to.Value) / ProjectileSpeedFor(fxName), 0.08f, 1.5f);
    }

    private void SpawnFxProjectile(FxCast cast, int targetId, string fxName, float lateral = 0f)
    {
        var from = WorldPosOf(cast.Caster);
        var to = WorldPosOf(targetId);
        if (from == null || to == null)
        {
            int anchorId = targetId == 0 ? cast.Caster : targetId;
            if (FxBodyOf(anchorId) is not { } parent) return;
            var grade = CastFxGrade(cast, FxFollow.Global(parent).Origin, fxName, merge: false);
            Fx.Place(fxName, parent, new Vector3(0, ProjectileFxHeight, 0), oneShot: true, 1f, false, grade, budgeted: true,
                CastAudience(cast));
            return;
        }

        var start = from.Value + new Vector3(0, ProjectileFxHeight, 0);
        var end = to.Value + new Vector3(0, ProjectileFxHeight, 0);
        if (lateral != 0f)
        {
            var side = (end - start).Cross(Vector3.Up);
            if (side.LengthSquared() > 0.0001f) start += side.Normalized() * lateral;
        }
        var flightGrade = CastFxGrade(cast, start, fxName, merge: false);
        if (Fx.Place(fxName, this, start, oneShot: false, 1f, false, flightGrade, budgeted: true, CastAudience(cast))
            is not { } flight)
            return;
        flight.Poolable = true;
        flight.HomingTarget = _ents.TryGetValue(targetId, out var te) ? te.Body : null;
        flight.HomingPoint = end;
        flight.HomingHeight = ProjectileFxHeight;
        flight.FlightSpeed = ProjectileSpeedFor(fxName);
        flight.AimAlong(end - start);
    }

    private bool SpawnFxAtImpact(FxCast cast, int targetId, string fxName, int targetPart, short[] data)
    {
        if (targetId >= 0 && SkillFxTarget.IsTerrain(targetPart))
        {
            if (FxBodyOf(targetId == 0 ? cast.Caster : targetId) is not { } body) return false;
            var at = FxFollow.Global(body).Origin + new Vector3(0, 0.15f, 0);
            Fx.Place(fxName, this, at, oneShot: true, 1f, false, CastFxGrade(cast, at, fxName, merge: true), budgeted: true,
                CastAudience(cast));
            return true;
        }
        if (!SkillFxTarget.MatchesPacket(targetPart, targetId)) return false;
        if (targetId >= 0)
        {
            SpawnOwnedFx(targetId == 0 ? cast.Caster : targetId, SkillFxImpactPhase, fxName, targetPart, cast, oneShot: true);
            return true;
        }

        if (data.Length > 2)
        {
            var pos = GroundPos(data[0], data[2], 0f, 0f) + new Vector3(0, 0.15f, 0);
            Fx.Place(fxName, this, pos, oneShot: true, 1f, false, CastFxGrade(cast, pos, fxName, merge: true), budgeted: true,
                CastAudience(cast));
            return true;
        }

        return false;
    }

    private void SpawnOwnedFx(int entityId, int phase, string fxName, int encodedPart, FxCast cast,
        bool oneShot = false)
    {
        if (FxBodyOf(entityId) is not { } body) return;
        var grade = CastFxGrade(cast, FxFollow.Global(body).Origin, fxName, merge: oneShot);
        if (grade == FxGrade.Skip) return;
        int value = Mathf.Abs(encodedPart);
        int first = value % 1000;
        int second = value / 1000;
        var audience = CastAudience(cast);
        SpawnOwnedFxPart(body, entityId, cast.Skill, phase, fxName, first, encodedPart < 0, oneShot, grade, audience);
        if (second > 0)
            SpawnOwnedFxPart(body, entityId, cast.Skill, phase, fxName, second, encodedPart < 0, oneShot, grade, audience);
    }

    private void SpawnOwnedFxPart(Node3D body, int entityId, int skillId, int phase, string fxName, int part,
        bool worldSentinel, bool oneShot, FxGrade grade, FxAudience audience)
    {
        var node = Fx.Place(fxName, body, Vector3.Zero, oneShot, 1f, false, grade, budgeted: true, audience);
        if (node == null) return;
        var skel = _ents.TryGetValue(entityId, out var ent) ? ent.Skeleton : null;
        if (skel == null || !GodotObject.IsInstanceValid(skel)) skel = FindFirst<Skeleton3D>(body);
        if (skel != null && !worldSentinel && part >= 0 && part < skel.GetBoneCount())
            node.PinBone(skel, part, skel, Vector3.Zero, Vector3.Back);
        else if (skel != null)
            node.Pin(body, skel, Vector3.Zero, Vector3.Back);
        else if (!worldSentinel && ent != null && TryCrowdBoneLocal(ent, part, out var boneAt))
            node.Position = boneAt;
        if (oneShot) return;

        node.BundleLife = node.BundleLife > FxPartDef.Epsilon ? Mathf.Min(node.BundleLife, CastFxMaxLife) : CastFxMaxLife;
        var key = (entityId, skillId, phase);
        if (!_skillFx.TryGetValue(key, out var list)) _skillFx[key] = list = new List<FxInstance>();
        list.Add(node);
    }

    private void StopSkillFx(int casterId, int skillId, int? phase = null)
    {
        if (!phase.HasValue) _castGrades.Forget(casterId, skillId);
        _skillFxScratch.Clear();
        foreach (var key in _skillFx.Keys)
            if (key.Caster == casterId && key.Skill == skillId && (!phase.HasValue || key.Phase == phase.Value))
                _skillFxScratch.Add(key);
        foreach (var key in _skillFxScratch) DropSkillFx(key);
    }

    private void SkillFxForgetEntity(int id)
    {
        _skillFxScratch.Clear();
        foreach (var key in _skillFx.Keys)
            if (key.Caster == id) _skillFxScratch.Add(key);
        foreach (var key in _skillFxScratch) DropSkillFx(key);
    }

    private void PruneSkillFx(double now)
    {
        if (now < _skillFxPruneAt) return;
        _skillFxPruneAt = now + SkillFxPruneInterval;
        _skillFxScratch.Clear();
        foreach (var (key, list) in _skillFx)
        {
            if (key.Caster != _myId && !_ents.ContainsKey(key.Caster))
            {
                _skillFxScratch.Add(key);
                continue;
            }
            list.RemoveAll(node => !GodotObject.IsInstanceValid(node) || node.Parked);
            if (list.Count == 0) _skillFxScratch.Add(key);
        }
        foreach (var key in _skillFxScratch) DropSkillFx(key);
    }

    private void DropSkillFx((int Caster, int Skill, int Phase) key)
    {
        if (!_skillFx.Remove(key, out var list)) return;
        foreach (var node in list)
            if (GodotObject.IsInstanceValid(node)) Fx.Recycle(node);
    }
}
