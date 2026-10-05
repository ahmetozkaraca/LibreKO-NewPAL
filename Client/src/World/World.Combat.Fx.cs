using System.Collections.Generic;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private const string PlainImpactFx = "damage0_1";
    private const string ElementImpactSuffix = "_sword_target0_1";
    private const float CastFxMaxLife = 8f;
    private const double SkillFxPruneInterval = 1.0;
    private const int SkillFxCastPhase = 1;
    private const int SkillFxEffectPhase = 2;
    private const int SkillFxImpactPhase = 3;
    private const int SkillFxPartSpan = 1000;
    private const float GroundFxLift = 0.15f;
    private const double FallbackTravelSeconds = 0.2;
    private const float MinTravelSeconds = 0.08f;
    private const float MaxTravelSeconds = 1.5f;
    private const float LateralEpsilon = 0.0001f;
    private const float HitBoxMinHeight = 0.2f;
    private const float HitBoxRadiusShare = 0.7f;
    private const float HitBoxFloor = 0.2f;
    private const float HitBoxHeight = 1.6f;
    private const float HitSpreadShare = 0.55f;
    private const float HitLowShare = 0.30f;
    private const float HitHighShare = 0.85f;
    private const float Half = 0.5f;
    private const int AreaImpactTarget = SkillFxTarget.AreaImpactTarget;
    private const int NoFxTarget = -1;
    private const float StraightArrowReachSlack = 0.5f;
    private static readonly string[] ImpactElements = { "fire", "ice", "lighting", "poison" };
    private static readonly Dictionary<string, string> ElementImpactNames = new();

    private readonly FxImpactMerger _impactMerger = new();
    private readonly FxCastGrades _castGrades = new();
    private readonly List<(int Caster, int Skill, int Phase)> _skillFxScratch = new();
    private double _skillFxPruneAt;

    private readonly record struct FxCast(int Caster, int Skill, FxRelation Relation);

    private static string ElementImpactFx(string element)
    {
        if (!ElementImpactNames.TryGetValue(element, out var name))
            ElementImpactNames[element] = name = element + ElementImpactSuffix;
        return name;
    }

    private void SpawnHitImpact(Ent victim, int[]? attackerGear)
    {
        string? element = HitElement(attackerGear);
        var relation = StrikeRelation(victim);
        var audience = relation == FxRelation.Own ? FxAudience.Self
            : relation == FxRelation.Ally ? FxAudience.Party
            : AudienceOf(victim);
        if (element == null)
        {
            Vector3 hitPoint = RandomHitPoint(victim);
            Fx.Emit(PlainImpactFx, new Transform3D(Basis.Identity, hitPoint), oneShot: true,
                CombatFxGrade(audience, hitPoint, PlainImpactFx, merge: true), audience);
            return;
        }
        string fxName = ElementImpactFx(element);
        var body = FollowedBody(victim);
        var centre = new Vector3(0f, EntityLocalBox(victim).GetCenter().Y, 0f);
        var anchor = FxFollow.Global(body);
        var grade = CombatFxGrade(audience, anchor * centre, fxName, merge: true);
        if (Fx.Emit(fxName, anchor, oneShot: true, grade, audience) is { } fx)
            fx.Pin(body, body, centre, Vector3.Back);
    }

    private static string? HitElement(int[]? gear) =>
        gear == null ? null
        : WeaponElement(GearAt(gear, InventoryConstants.VisRightHand))
          ?? WeaponElement(GearAt(gear, InventoryConstants.VisLeftHand));

    private static int GearAt(int[] gear, int slot) => slot < gear.Length ? gear[slot] : 0;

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
        float distance = _camera == null ? 0f : FxSystem.CameraPosition.DistanceTo(at);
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
        {
            if (s.SelfFx1 != null) names.Add(s.SelfFx1);
            if (s.SelfFx2 != null) names.Add(s.SelfFx2);
            if (s.FlyingFx != null) names.Add(s.FlyingFx);
            if (s.TargetFx != null) names.Add(s.TargetFx);
        }
    }

    private static Aabb EntityLocalBox(Ent e)
    {
        if (e.HitFxBox is { } cached) return cached;
        bool first = true;
        var box = new Aabb();
        var inv = EntityXform(e).AffineInverse();
        foreach (var mi in ModelMeshes(e.Body))
        {
            if (mi.Mesh == null || !mi.Visible) continue;
            var b = (inv * mi.GlobalTransform) * mi.GetAabb();
            box = first ? b : box.Merge(b);
            first = false;
        }
        if (first || box.Size.Y < HitBoxMinHeight)
        {
            float reach = e.Radius * HitBoxRadiusShare;
            box = new Aabb(new Vector3(-reach, HitBoxFloor, -reach), new Vector3(reach * 2f, HitBoxHeight, reach * 2f));
        }
        e.HitFxBox = box;
        return box;
    }

    private static List<MeshInstance3D> ModelMeshes(Node body)
    {
        var list = new List<MeshInstance3D>();
        Walk(body);
        return list;

        void Walk(Node n)
        {
            if (n is FxInstance or FxWeaponGlow) return;
            if (n is MeshInstance3D mi) list.Add(mi);
            foreach (var c in n.Kids()) Walk(c);
        }
    }

    private Vector3 RandomHitPoint(Ent e)
    {
        var box = EntityLocalBox(e);
        var p = box.Position + new Vector3(
            box.Size.X * (Half + (GD.Randf() - Half) * HitSpreadShare),
            box.Size.Y * Mathf.Lerp(HitLowShare, HitHighShare, GD.Randf()),
            box.Size.Z * (Half + (GD.Randf() - Half) * HitSpreadShare));
        return EntityXform(e) * p;
    }

    private void SpawnFxOn(int id, string fxName, float y)
    {
        if (FxBodyOf(id) is not { } body) return;
        if (Fx.Emit(fxName, FxFollow.Global(body), oneShot: true, FxGrade.Full, FxAudience.Self) is { } fx)
            fx.Pin(body, body, new Vector3(0f, y, 0f), Vector3.Back);
    }

    private static float ProjectileSpeedFor(string? fxName) =>
        Mathf.Max(fxName != null ? Fx.AuthoredVelocity(fxName) : 0f, ProjectileFxSpeed);

    private void LaunchFlight(int casterId, int targetId, SkillData.Skill s, short[] data, bool own)
    {
        StopSkillFx(casterId, s.Id, SkillFxCastPhase);
        if (s.IsMelee || s.SelfAnim2 != 0)
            PlaySkillAction(casterId, SkillAnim(casterId, s, true), ClipsForCast(s), ActionRankSkill);
        var from = WorldPosOf(casterId);
        Vector3? impact = targetId < 0 ? AreaImpactPoint(data) : null;
        var aim = impact ?? WorldPosOf(targetId);
        if (own) ClearPendingCast(s.Id);
        if (from == null || aim == null)
        {
            if (own) EndCast(s.Id);
            return;
        }
        if (s.FlyingFx != null) AudioFxAt(s.FlyingFxId, casterId);

        var cast = new FxCast(casterId, s.Id, FxRelationOf(casterId, targetId));
        bool area = targetId < 0;
        var offsets = Volley.Offsets(s.NeedsFlying ? s.NeedArrow : 1);
        var reach = new Vector3(aim.Value.X - from.Value.X, 0f, aim.Value.Z - from.Value.Z);
        float rise = aim.Value.Y - from.Value.Y;
        for (int k = 0; k < offsets.Length; k++)
        {
            bool guided = k == 0 && !area && s.FlightHomes;
            Vector3 end = area || guided ? aim.Value : from.Value + reach.Rotated(Vector3.Up, offsets[k]) + new Vector3(0f, rise, 0f);
            if (!area && !guided && own && WorldPosOf(FirstHostileAlong(from.Value, end)) is { } struck) end = struck;
            if (s.FlyingFx != null)
                SpawnFxProjectile(cast, guided ? targetId : AreaImpactTarget, s.FlyingFx, 0f, guided ? null : end);
            if (!own) continue;
            double travel = ProjectileTravelTime(casterId, guided ? targetId : AreaImpactTarget, s.FlyingFx, guided ? null : end);
            _pendingCasts.Add(new PendingCast
            {
                EffectTime = Now() + travel + k * VolleyHitGapSeconds,
                SkillId = s.Id,
                TargetId = area || guided ? targetId : AreaImpactTarget,
                Stage = PendingEffecting,
                Data = area ? data : null,
                Straight = !area && !guided,
                From = from.Value,
                To = end,
            });
        }
    }

    private int FirstHostileAlong(Vector3 from, Vector3 to)
    {
        var candidates = new List<VolleyCandidate>();
        foreach (var (id, e) in _ents)
            if (e.Attackable && !e.Dead)
                candidates.Add(new VolleyCandidate(id, e.Body.Position.X, e.Body.Position.Z, e.Radius + StraightArrowReachSlack));
        return Volley.FirstAlong(from.X, from.Z, to.X, to.Z, candidates);
    }

    private Vector3? AreaImpactPoint(short[] data) =>
        data.Length > 2 ? GroundPos(data[0], data[2], 0f, 0f) : null;

    private double ProjectileTravelTime(int casterId, int targetId, string? fxName, Vector3? impact = null)
    {
        var from = WorldPosOf(casterId);
        var to = impact ?? WorldPosOf(targetId);
        if (from == null || to == null) return FallbackTravelSeconds;
        return Mathf.Clamp(from.Value.DistanceTo(to.Value) / ProjectileSpeedFor(fxName), MinTravelSeconds, MaxTravelSeconds);
    }

    private void SpawnFxProjectile(FxCast cast, int targetId, string fxName, float lateral = 0f, Vector3? impact = null)
    {
        var lift = new Vector3(0f, ProjectileFxHeight, 0f);
        var from = WorldPosOf(cast.Caster);
        var to = impact ?? WorldPosOf(targetId);
        if (from == null || to == null)
        {
            int anchorId = targetId == 0 ? cast.Caster : targetId;
            if (FxBodyOf(anchorId) is not { } parent) return;
            var anchor = FxFollow.Global(parent);
            var grade = CastFxGrade(cast, anchor.Origin, fxName, merge: false);
            if (Fx.Emit(fxName, anchor, oneShot: true, grade, CastAudience(cast)) is { } fx)
                fx.Pin(parent, parent, lift, Vector3.Back);
            return;
        }

        var start = from.Value + lift;
        var end = to.Value + lift;
        if (lateral != 0f)
        {
            var side = (end - start).Cross(Vector3.Up);
            if (side.LengthSquared() > LateralEpsilon) start += side.Normalized() * lateral;
        }
        var flightGrade = CastFxGrade(cast, start, fxName, merge: false);
        if (Fx.Emit(fxName, new Transform3D(Basis.Identity, start), oneShot: false, flightGrade, CastAudience(cast))
            is not { } flight)
            return;
        flight.Fly(_ents.TryGetValue(targetId, out var te) ? te.Body : null, end, ProjectileFxHeight,
            ProjectileSpeedFor(fxName), end - start);
    }

    private bool SpawnFxAtImpact(FxCast cast, int targetId, string fxName, int targetPart, short[] data,
        bool areaCast)
    {
        int entityId = targetId == 0 ? cast.Caster : targetId;
        switch (SkillFxTarget.Placement(targetPart, targetId, areaCast))
        {
            case ImpactFxPlacement.UnderEntity:
                if (FxBodyOf(entityId) is not { } body) return false;
                EmitGroundFx(cast, fxName, FxFollow.Global(body).Origin);
                return true;
            case ImpactFxPlacement.OnEntity:
                SpawnOwnedFx(entityId, SkillFxImpactPhase, fxName, targetPart, cast, oneShot: true);
                return true;
            case ImpactFxPlacement.AtImpactPoint when AreaImpactPoint(data) is { } point:
                EmitGroundFx(cast, fxName, point);
                return true;
            default:
                return false;
        }
    }

    private void EmitGroundFx(FxCast cast, string fxName, Vector3 ground)
    {
        var at = ground + new Vector3(0f, GroundFxLift, 0f);
        Fx.Emit(fxName, new Transform3D(Basis.Identity, at), oneShot: true, CastFxGrade(cast, at, fxName, merge: true),
            CastAudience(cast));
    }

    private void SpawnOwnedFx(int entityId, int phase, string fxName, int encodedPart, FxCast cast,
        bool oneShot = false)
    {
        if (FxBodyOf(entityId) is not { } body) return;
        var grade = CastFxGrade(cast, FxFollow.Global(body).Origin, fxName, merge: oneShot);
        if (grade == FxGrade.Skip) return;
        int value = Mathf.Abs(encodedPart);
        int first = value % SkillFxPartSpan;
        int second = value / SkillFxPartSpan;
        var audience = CastAudience(cast);
        SpawnOwnedFxPart(body, entityId, cast.Skill, phase, fxName, first, encodedPart < 0, oneShot, grade, audience);
        if (second > 0)
            SpawnOwnedFxPart(body, entityId, cast.Skill, phase, fxName, second, encodedPart < 0, oneShot, grade, audience);
    }

    private Skeleton3D? FxSkeletonOf(Ent? ent, Node3D body)
    {
        if (ent == null) return body.FindFirst<Skeleton3D>();
        if (InCrowd(ent)) return null;
        if (ent.Skeleton != null && GodotObject.IsInstanceValid(ent.Skeleton)) return ent.Skeleton;
        return ent.Rig != null ? body.FindFirst<Skeleton3D>() : null;
    }

    private void SpawnOwnedFxPart(Node3D body, int entityId, int skillId, int phase, string fxName, int part,
        bool worldSentinel, bool oneShot, FxGrade grade, FxAudience audience)
    {
        if (Fx.Emit(fxName, FxFollow.Global(body), oneShot, grade, audience) is not { } node) return;
        var ent = _ents.TryGetValue(entityId, out var found) ? found : null;
        var skel = FxSkeletonOf(ent, body);
        if (skel != null && !worldSentinel && part >= 0 && part < skel.GetBoneCount())
            node.PinBone(skel, part, skel, Vector3.Zero, Vector3.Back);
        else if (skel != null)
            node.Pin(body, skel, Vector3.Zero, Vector3.Back);
        else if (!worldSentinel && ent != null && TryCrowdBoneLocal(ent, part, out var boneAt))
            node.Pin(body, body, boneAt, Vector3.Back);
        else
            node.Pin(body, body, Vector3.Zero, Vector3.Back);
        if (oneShot) return;

        if (phase != SkillFxEffectPhase || !Fx.LoopsForever(fxName))
            node.BundleLife = node.BundleLife > FxPartDef.Epsilon ? Mathf.Min(node.BundleLife, CastFxMaxLife) : CastFxMaxLife;
        var key = (entityId, skillId, phase);
        if (!_skillFx.TryGetValue(key, out var list)) _skillFx[key] = list = new List<FxInstance>();
        node.Holder = list;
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
            for (int i = list.Count - 1; i >= 0; i--)
                if (!OwnsSkillFx(list, list[i])) list.RemoveAt(i);
            if (list.Count == 0) _skillFxScratch.Add(key);
        }
        foreach (var key in _skillFxScratch) DropSkillFx(key);
    }

    private static bool OwnsSkillFx(List<FxInstance> list, FxInstance node) =>
        GodotObject.IsInstanceValid(node) && !node.Parked && node.Holder == list;

    private void DropSkillFx((int Caster, int Skill, int Phase) key)
    {
        if (!_skillFx.Remove(key, out var list)) return;
        foreach (var node in list)
            if (OwnsSkillFx(list, node)) Fx.Recycle(node);
    }
}
