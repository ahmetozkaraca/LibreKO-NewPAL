using System;
using System.Collections.Generic;
using Godot;
using LibreKO.Crowd;

namespace LibreKO;

public partial class World
{
    private const double RecentAttackerSeconds = 10.0;
    private const int DemotionsPerFrame = 4;
    private const double BodyFollowSeconds = 2.0;
    private static readonly StringName CrowdShineGlobal = new("crowd_shine");

    private static bool _crowdShineAdded;
    private CrowdRenderer? _crowd;
    private readonly Dictionary<int, double> _recentAttackers = new();
    private readonly List<TierCandidate> _tierCandidates = new();
    private readonly List<Ent> _tierEnts = new();
    private readonly List<int> _tierRanked = new();
    private readonly List<int> _crowdExpired = new();
    private readonly List<int> _forgetAttackers = new();
    private readonly List<Ent> _promotions = new();
    private readonly List<Ent> _demotions = new();
    private bool[] _tierWant = Array.Empty<bool>();
    private double _tierPassAt;
    private static readonly Projection.Planes[] CrowdFrustumPlanes =
    {
        Projection.Planes.Near, Projection.Planes.Far, Projection.Planes.Left,
        Projection.Planes.Top, Projection.Planes.Right, Projection.Planes.Bottom,
    };
    private readonly Plane[] _crowdFrustum = new Plane[CrowdFrustumPlanes.Length];

    private sealed class EntAnchorSource : IFxAnchorSource
    {
        public readonly Dictionary<Node3D, Ent> Bodies = new(ReferenceEqualityComparer.Instance);

        public bool TryAnchor(Node3D node, out Transform3D world)
        {
            if (Bodies.TryGetValue(node, out var e))
            {
                world = EntityXform(e);
                return true;
            }
            world = default;
            return false;
        }
    }

    private readonly EntAnchorSource _anchors = new();

    private void CrowdInit()
    {
        FxFollow.Source = _anchors;
        if (!CrowdRenderer.Supported) return;
        if (!_crowdShineAdded)
        {
            RenderingServer.GlobalShaderParameterAdd(CrowdShineGlobal, RenderingServer.GlobalShaderParameterType.Vec4, new Vector4());
            _crowdShineAdded = true;
        }
        _crowd = new CrowdRenderer(GetWorld3D().Scenario);
        _crowd.SetShadows(CrowdSettings.CharacterShadows == ShadowCasters.All);
        CrowdSettings.Changed += OnCrowdSettingsChanged;
    }

    private void CrowdDispose()
    {
        if (FxFollow.Source == _anchors) FxFollow.Source = null;
        CrowdSettings.Changed -= OnCrowdSettingsChanged;
        _crowd?.Dispose();
        _crowd = null;
    }

    private void OnCrowdSettingsChanged()
    {
        _tierPassAt = 0;
        _crowd?.SetShadows(CrowdSettings.CharacterShadows == ShadowCasters.All);
        ReapplyEntityRanges();
    }

    private void NoteAttacker(int attackerId, int targetId)
    {
        if (targetId == _myId && attackerId != _myId && attackerId >= 0) _recentAttackers[attackerId] = Now();
    }

    private static bool InCrowd(Ent e) => e.CrowdModel != null && e.Rig == null;

    private static bool NodeVisual(Ent e) => e.CrowdModel == null || e.Rig != null;

    private bool TryBuildCrowdEntity(EntitySnapshot info, PackedScene scene, string label, Vector3 pos, bool grounded)
    {
        if (_crowd == null || scene.ResourcePath.Length == 0) return false;
        if (CrowdModelFor(scene.ResourcePath, scene) is not { Ready: true } model) return false;
        float scale = info.Size > 0 ? info.Size / 100f : 1f;
        var body = new Node3D { Position = pos, RotationDegrees = new Vector3(0, SpawnYaw(info), 0) };
        body.AddChild(NameLabel(label, model.TopY * scale + NameLift));
        _entities.AddChild(body);
        var ent = NewEnt(info, body, pos, grounded, 0f, SpawnYaw(info), "(crowd rig)");
        ent.CrowdModel = model;
        ent.Scale = scale;
        (ent.Radius, ent.BoundRadius) = RadiiOf(ScaledBounds(model, scale));
        ent.HitFxBox = ScaledBounds(model, scale);
        ent.CrowdSlot = _crowd.TakeSlot();
        body.ChildEnteredTree += child => CarryBody(ent, child);
        body.ChildExitingTree += child => DropCarried(ent, child);
        _ents[info.Id] = ent;
        _anchors.Bodies[body] = ent;
        ApplyCrowdLook(ent);
        FinishEntity(ent, info, body);
        _tierPassAt = 0;
        return true;
    }

    private static void CarryBody(Ent e, Node child)
    {
        if (child is FxInstance) return;
        e.BodyCarried++;
        if (child.Name == TransformNodeName) e.Transformed = true;
        FlushBody(e);
    }

    private static void DropCarried(Ent e, Node child)
    {
        if (child is FxInstance) return;
        e.BodyCarried--;
        if (child.Name != TransformNodeName) return;
        e.Transformed = false;
        if (e.Rig != null) return;
        ForgetAnimations(e.Anim);
        e.Anim = null;
        e.Clip = null;
    }

    private void OnPartyRosterChanged()
    {
        _tierPassAt = 0;
        ReapplyEntityRanges();
    }

    private void ApplySelfShadows()
    {
        if (_selfVisual == null || !GodotObject.IsInstanceValid(_selfVisual)) return;
        var cast = CrowdSettings.CharacterShadows == ShadowCasters.Off
            ? GeometryInstance3D.ShadowCastingSetting.Off
            : GeometryInstance3D.ShadowCastingSetting.On;
        foreach (var mi in FindAll<MeshInstance3D>(_selfVisual))
            if (mi.CastShadow != cast) mi.CastShadow = cast;
    }

    private Node3D FollowedBody(Ent e)
    {
        if (NodeVisual(e)) return e.Body;
        e.BodyFollowUntil = Now() + BodyFollowSeconds;
        if (e.BodyStale) FlushBody(e);
        return e.Body;
    }

    private Node3D? FxBodyOf(int charId) =>
        charId == _myId ? _self : _ents.TryGetValue(charId, out var e) ? e.Body : null;

    private static Transform3D EntityXform(Ent e) =>
        new(Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(e.Yaw), 0f)), e.Pos);

    private static Aabb ScaledBounds(CrowdModel model, float scale) =>
        new(model.Bounds.Position * scale, model.Bounds.Size * scale);

    private bool CrowdPending(EntitySnapshot info)
    {
        if (_crowd == null || info.ObjectType == NpcTypes.ObjectType.MapObject) return false;
        if (BodyScenePath(info.IsNpc, info.IsNpc ? info.ModelId : info.Race) is not { } path) return false;
        if (SceneNow(path) is not { } scene) return false;
        return CrowdModelFor(path, scene) is { Ready: false, Failed: false };
    }

    private void ApplyCrowdLook(Ent e)
    {
        if (_crowd == null || e.CrowdSlot < 0) return;
        _lookScratch.Clear();
        CollectCrowdLook(e, _lookScratch);
        foreach (int bucket in e.CrowdBuckets)
        {
            bool kept = false;
            foreach (var (b, _) in _lookScratch) if (b == bucket) { kept = true; break; }
            if (!kept) _crowd.RemoveMember(bucket, e.CrowdSlot);
        }
        e.CrowdBuckets.Clear();
        foreach (var (bucket, param) in _lookScratch)
        {
            _crowd.SetMember(bucket, e.CrowdSlot, param);
            e.CrowdBuckets.Add(bucket);
        }
    }

    private void ReleaseCrowd(Ent e)
    {
        if (_crowd == null || e.CrowdSlot < 0) return;
        foreach (int bucket in e.CrowdBuckets) _crowd.RemoveMember(bucket, e.CrowdSlot);
        e.CrowdBuckets.Clear();
        _crowd.ReleaseSlot(e.CrowdSlot);
        e.CrowdSlot = -1;
    }

    private void CrowdFrame(double now, Vector3 selfPos)
    {
        if (_crowd == null) return;
        PollCrowdBakes();
        if (now >= _tierPassAt) ChooseTiers(now, selfPos);
        RunDemotions();
        RunPromotions();
        _crowdExpired.Clear();
        _crowd.TakeExpiredBuckets(now, _crowdExpired);
        foreach (int id in _crowdExpired)
            if (_crowdBucketKeys.Remove(id, out var key)) _crowdBucketIds.Remove(key);
    }

    private void ChooseTiers(double now, Vector3 selfPos)
    {
        _tierPassAt = now + CrowdTiering.PassInterval;
        _forgetAttackers.Clear();
        foreach (var (id, at) in _recentAttackers)
            if (now - at > RecentAttackerSeconds || !_ents.ContainsKey(id)) _forgetAttackers.Add(id);
        foreach (int id in _forgetAttackers) _recentAttackers.Remove(id);

        _tierCandidates.Clear();
        _tierEnts.Clear();
        foreach (var (id, e) in _ents)
        {
            if (e.CrowdModel is not { Ready: true } || e.Parked || e.RigAnim != null || e.Transformed
                || (e.Anim != null && e.Rig == null))
                continue;
            bool forced = id == _selectedId || IsPartyMember(id) || _recentAttackers.ContainsKey(id);
            bool recent = now - e.TierChangedAt < CrowdTiering.MinDwellSeconds;
            _tierCandidates.Add(new TierCandidate(e.Pos.DistanceSquaredTo(selfPos), forced, e.Rig != null,
                                                  CrowdCapable: true, recent));
            _tierEnts.Add(e);
        }
        if (_tierWant.Length < _tierCandidates.Count) _tierWant = new bool[_tierCandidates.Count * 2];
        int quota = _crowd!.Failed ? _tierCandidates.Count : CrowdSettings.DetailedCharacters;
        CrowdTiering.Choose(_tierCandidates, quota, _tierWant, _tierRanked);

        _promotions.Clear();
        _demotions.Clear();
        for (int i = 0; i < _tierEnts.Count; i++)
        {
            var e = _tierEnts[i];
            e.WantDetailed = _tierWant[i];
            if (e.WantDetailed && e.Rig == null) _promotions.Add(e);
            else if (!e.WantDetailed && e.Rig != null) _demotions.Add(e);
        }
        _promotions.Sort((a, b) => a.Pos.DistanceSquaredTo(selfPos).CompareTo(b.Pos.DistanceSquaredTo(selfPos)));
    }

    private void RunDemotions()
    {
        int done = 0;
        while (_demotions.Count > 0 && done < DemotionsPerFrame)
        {
            var e = _demotions[^1];
            _demotions.RemoveAt(_demotions.Count - 1);
            if (e.WantDetailed || e.Rig == null || !_ents.TryGetValue(e.Id, out var live) || live != e) continue;
            DemoteEntity(e);
            done++;
        }
    }

    private void RunPromotions()
    {
        if (_promotions.Count == 0) return;
        _spawnWatch.Restart();
        double budget = SpawnQueue<PendingSpawn>.BaseBudgetMs;
        int at = 0;
        while (at < _promotions.Count && _spawnWatch.Elapsed.TotalMilliseconds < budget)
        {
            var e = _promotions[at];
            if (!e.WantDetailed || e.Rig != null || !_ents.TryGetValue(e.Id, out var live) || live != e || e.Parked)
            {
                _promotions.RemoveAt(at);
                continue;
            }
            if (!ScenesReady(RigPaths(e))) { at++; continue; }
            _promotions.RemoveAt(at);
            PromoteEntity(e);
        }
    }

    private string[] RigPaths(Ent e)
    {
        if (e.RigPaths != null) return e.RigPaths;
        _lookPaths.Clear();
        if (BodyScenePath(e.IsNpc, e.IsNpc ? e.ModelId : e.Race) is { } body) _lookPaths.Add(body);
        CollectLookPaths(_lookPaths, e.IsNpc, e.Race, e.Face, e.Hair, e.Gear, e.HelmetHidden, e.NpcType, e.NpcId, e.ClanGrade);
        return e.RigPaths = _lookPaths.ToArray();
    }

    private void PromoteEntity(Ent e)
    {
        var scene = e.IsNpc ? ResolveMobScene(e.ModelId) : ResolvePlayerScene(e.Race);
        if (scene == null) return;
        double now = Now();
        var (visual, anim) = MakeRig(scene, e.Scale);
        e.Body.AddChild(visual);
        e.Rig = visual;
        e.TierChangedAt = now;
        FlushBody(e);
        AttachRigParts(e);
        e.Anim = anim;
        e.Skeleton = FindFirst<Skeleton3D>(visual);
        e.AnimActive = true;
        e.Rate = AnimationRate.Full;
        e.AnimAccum = 0;
        e.TierStale = true;
        e.HitFxBox = null;
        if (anim != null) SyncRigFromMotion(anim, e, now);
        if (e.Alpha < 1f) StealthSetBodyAlpha(e.Body, e.Alpha);
        if (e.IsGm) ApplyGmFx(e.Id, Net.I.GmFxVisible(e.Id, e.IsGm));
    }

    private void AttachRigParts(Ent e)
    {
        e.DefaultParts = CapturePartDefaults(e.Body);
        if (!e.IsNpc)
        {
            e.Flinch = Flinch.Attach(e.Body);
            GraftEquipment(e.Body, e.Race, e.Face, e.Gear, e.Hair, e.HelmetHidden);
            DressCape(e.Body, e.CapeId, e.CapeR, e.CapeG, e.CapeB, e.IsGm, e.Race);
        }
        AttachWeapons(e.Body, e.Gear, e.NpcType, e.NpcId);
        if (e.IsNpc)
        {
            AttachCharacterFxPlugs(e.Body, _mobIndex != null && _mobIndex.TryGetValue(e.ModelId, out var stem) ? stem : "");
        }
        else
        {
            AttachClanGauntlet(e.Body, e.Race, e.ClanGrade);
            e.WingAnims = AttachWings(e.Body, e.Gear, e.Race, _zone, scenes: SceneAt);
            e.WingsActive = true;
            Array.Clear(e.WingClips);
            AttachHandFx(e.Body, e.Gear, e.Race, _zone);
        }
        e.RenderDistance = -1f;
        RefreshEntityRenderCost(e);
    }

    private void DemoteEntity(Ent e)
    {
        double now = Now();
        e.TierChangedAt = now;
        Cape.On(e.Body)?.Remove();
        if (e.Anim != null) SyncMotionFromRig(e.Anim, e, now);
        ForgetAnimations(e.Anim);
        if (e.WingAnims != null)
            foreach (var wing in e.WingAnims) ForgetAnimations(wing);
        foreach (var child in e.Body.GetChildren())
            if (child is WeaponTrail or ItemShineLight) child.QueueFree();
        if (e.Rig != null && GodotObject.IsInstanceValid(e.Rig)) e.Rig.QueueFree();
        e.Rig = null;
        e.Anim = null;
        e.Skeleton = null;
        e.Flinch = null;
        e.WingAnims = null;
        e.DefaultParts = new();
        e.HitFxBox = ScaledBounds(e.CrowdModel!, e.Scale);
        if (e.IsGm)
        {
            SetGmAura(e.Body, false);
            ApplyGmFx(e.Id, Net.I.GmFxVisible(e.Id, e.IsGm));
        }
    }

    private void WriteCrowdPose(Ent e, double now, Span<float> poses)
    {
        var model = e.CrowdModel!;
        bool shown = e.Rig == null && e.Anim == null && !e.Parked && e.Alpha >= StealthCullAlpha && model.Ready;
        if (!shown)
        {
            CrowdPacking.Hide(poses, e.CrowdSlot);
            return;
        }
        var sample = e.Motion.Sample(now);
        var a = model.Pick(sample.A, sample.TimeA);
        e.CrowdFrame = a.Frame;
        var pose = new CrowdPose
        {
            Position = e.Pos,
            YawRadians = Mathf.DegToRad(e.Yaw),
            Scale = e.Scale,
            CullRadius = e.BoundRadius,
            CullCenterY = e.HitFxBox is { } box ? box.GetCenter().Y : 0f,
            Alpha = e.Alpha,
            A = a,
        };
        if (sample.Blending)
        {
            pose.FrameB = model.Pick(sample.B, sample.TimeB).Frame;
            pose.WeightB = sample.WeightB;
        }
        else pose.FrameB = a.Frame;
        CrowdPacking.WriteEntity(poses, e.CrowdSlot, pose);
    }

    private void SubmitCrowd()
    {
        if (_crowd == null || _camera == null) return;
        double now = Now();
        var shine = new Vector4(ItemShine.Envelope(1, now, 0), ItemShine.Envelope(2, now, 0),
                                ItemShine.Envelope(3, now, 0), ItemShine.Envelope(4, now, 0));
        RenderingServer.GlobalShaderParameterSet(CrowdShineGlobal, shine);
        var eye = _camera.GlobalTransform;
        var projection = _camera.GetCameraProjection();
        for (int k = 0; k < CrowdFrustumPlanes.Length; k++)
            _crowdFrustum[k] = eye * projection.GetProjectionPlane(CrowdFrustumPlanes[k]);
        _crowd.Submit(_camera.GlobalTransform, _crowdFrustum, CrowdSettings.CharacterDistance);
    }

    private void SyncCrowdBody(Ent e, double now)
    {
        if (e.BodyCarried > 0 || now < e.BodyFollowUntil || e.Id == _selectedId
            || CrowdTiering.BodySweepDue(e.Id, _entityFrame))
            FlushBody(e);
    }
}
