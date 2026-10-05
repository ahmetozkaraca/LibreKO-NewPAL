using System;
using System.Collections.Generic;
using Godot;
using LibreKO.Crowd;
using LibreKO.Domain;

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
    private readonly TopK _tierAttackers = new();
    private readonly TopK _tierRest = new();
    private readonly List<int> _crowdExpired = new();
    private readonly List<int> _forgetAttackers = new();
    private readonly List<Ent> _promotions = new();
    private readonly List<Ent> _demotions = new();
    private bool[] _tierWant = Array.Empty<bool>();
    private float[] _promotionKeys = Array.Empty<float>();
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
        RetargetFrameWork();
        Config.GraphicsChanged += RetargetFrameWork;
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
        Config.GraphicsChanged -= RetargetFrameWork;
        CrowdSettings.Changed -= OnCrowdSettingsChanged;
        _crowd?.Dispose();
        _crowd = null;
        ClearRigPool();
    }

    private void RetargetFrameWork() =>
        _frameWork.Retarget(ResolutionGovernor.FrameMs(Config.TargetFps,
            DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen()), Config.VSync));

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

    private bool TryBuildCrowdEntity(EntitySnapshot info, PackedScene scene, string label, Vector3 pos, bool grounded)
    {
        if (_crowd == null || scene.ResourcePath.Length == 0) return false;
        if (CrowdModelFor(scene.ResourcePath, scene, info.IsNpc) is not { Ready: true } model) return false;
        float scale = ScaleOf(info);
        float yaw = SpawnYaw(info);
        var body = new Node3D { Position = pos, RotationDegrees = new Vector3(0, yaw, 0) };
        body.AddChild(NameLabel(label, model.TopY * scale + NameLift));
        _entities.AddChild(body);
        var ent = NewEnt(info, body, pos, grounded, 0f, yaw, CrowdRigStem);
        SetVisual(ent, EntityVisual.Crowd);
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
        FlushBody(e, e.FlushedAt);
    }

    private static void DropCarried(Ent e, Node child)
    {
        if (child is FxInstance) return;
        e.BodyCarried--;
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
        foreach (var mi in _selfVisual.FindAll<MeshInstance3D>())
            if (mi.CastShadow != cast) mi.CastShadow = cast;
    }

    private Node3D FollowedBody(Ent e)
    {
        if (NodeVisual(e)) return e.Body;
        double now = Now();
        e.BodyFollowUntil = now + BodyFollowSeconds;
        if (e.BodyStale) FlushBody(e, now);
        return e.Body;
    }

    private Node3D? FxBodyOf(int charId) =>
        charId == _myId ? _self : _ents.TryGetValue(charId, out var e) ? e.Body : null;

    private static Aabb ScaledBounds(CrowdModel model, float scale) =>
        new(model.Bounds.Position * scale, model.Bounds.Size * scale);

    private bool CrowdPending(EntitySnapshot info)
    {
        if (_crowd == null || info.ObjectType == NpcTypes.ObjectType.MapObject) return false;
        if (BodyScenePath(info.IsNpc, info.IsNpc ? info.ModelId : info.Race) is not { } path) return false;
        if (SceneNow(path) is not { } scene) return false;
        return CrowdModelFor(path, scene, info.IsNpc) is { Ready: false, Failed: false };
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
        _spawnWatch.Restart();
        RunDemotions();
        RunPromotions(now);
        _frameWork.Spend(_spawnWatch.Elapsed.TotalMilliseconds);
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
            if (!EntityVisualRules.TierEligible(e.Facts) || e.RigAnim != null) continue;
            var claim = id == _selectedId || IsPartyMember(id) ? TierClaim.Pinned
                : _recentAttackers.ContainsKey(id) ? TierClaim.Attacker
                : TierClaim.None;
            bool recent = now - e.TierChangedAt < CrowdTiering.MinDwellSeconds;
            _tierCandidates.Add(new TierCandidate(e.Pos.DistanceSquaredTo(selfPos), claim, e.Rig != null, recent));
            _tierEnts.Add(e);
        }
        if (_tierWant.Length < _tierCandidates.Count) _tierWant = new bool[_tierCandidates.Count * 2];
        int quota = _crowd!.Failed ? _tierCandidates.Count : CrowdSettings.DetailedCharacters;
        CrowdTiering.Choose(_tierCandidates, quota, _tierWant, _tierAttackers, _tierRest);

        _promotions.Clear();
        _demotions.Clear();
        for (int i = 0; i < _tierEnts.Count; i++)
        {
            var e = _tierEnts[i];
            e.WantDetailed = _tierWant[i];
            if (e.WantDetailed && e.Rig == null) _promotions.Add(e);
            else if (!e.WantDetailed && e.Rig != null) _demotions.Add(e);
        }
        SortByDistance(_promotions, selfPos);
    }

    private void SortByDistance(List<Ent> ents, Vector3 from)
    {
        if (ents.Count < 2) return;
        if (_promotionKeys.Length < ents.Count) _promotionKeys = new float[ents.Count * 2];
        for (int i = 0; i < ents.Count; i++) _promotionKeys[i] = ents[i].Pos.DistanceSquaredTo(from);
        for (int i = 1; i < ents.Count; i++)
        {
            var e = ents[i];
            float key = _promotionKeys[i];
            int j = i - 1;
            for (; j >= 0 && _promotionKeys[j] > key; j--)
            {
                ents[j + 1] = ents[j];
                _promotionKeys[j + 1] = _promotionKeys[j];
            }
            ents[j + 1] = e;
            _promotionKeys[j + 1] = key;
        }
    }

    private void RunDemotions()
    {
        int done = 0;
        while (_demotions.Count > 0 && done < DemotionsPerFrame && _spawnWatch.Elapsed.TotalMilliseconds < _frameWork.Remaining)
        {
            var e = _demotions[^1];
            _demotions.RemoveAt(_demotions.Count - 1);
            if (!_ents.TryGetValue(e.Id, out var live) || live != e
                || !EntityVisualRules.Demotable(e.Facts, e.WantDetailed, e.Rig != null, e.RigAnim != null)) continue;
            DemoteEntity(e);
            done++;
        }
    }

    private void RunPromotions(double now)
    {
        int at = 0;
        while (at < _promotions.Count && _spawnWatch.Elapsed.TotalMilliseconds < _frameWork.Remaining)
        {
            var e = _promotions[at];
            if (!e.WantDetailed || e.Rig != null || !_ents.TryGetValue(e.Id, out var live) || live != e || e.Parked)
            {
                _promotions.RemoveAt(at);
                continue;
            }
            if (!ScenesReady(RigPaths(e))) { at++; continue; }
            _promotions.RemoveAt(at);
            PromoteEntity(e, now);
        }
        if (_promotions.Count == 0 && _spawnQueue.Count == 0 && _spawnWatch.Elapsed.TotalMilliseconds < _frameWork.Remaining)
            WarmOneRig();
    }

    private string[] RigPaths(Ent e)
    {
        if (e.RigPaths != null) return e.RigPaths;
        _lookPaths.Clear();
        if (BodyScenePath(e.IsNpc, e.IsNpc ? e.ModelId : e.Race) is { } body) _lookPaths.Add(body);
        CollectLookPaths(_lookPaths, e.IsNpc, e.Race, e.Face, e.Hair, e.Gear, e.HelmetHidden, e.NpcType, e.NpcId, e.ClanGrade);
        return e.RigPaths = _lookPaths.ToArray();
    }

    private void PromoteEntity(Ent e, double now)
    {
        var scene = e.IsNpc ? ResolveMobScene(e.ModelId) : ResolvePlayerScene(e.Race);
        if (scene == null || e.CrowdModel == null) return;
        var rig = TakeRig(e.CrowdModel.Path, scene, e.Scale, flinch: !e.IsNpc);
        e.Body.AddChild(rig.Visual);
        e.Pooled = rig;
        e.Rig = rig.Visual;
        SetVisual(e, EntityVisual.Detailed, now);
        FlushBody(e, now);
        e.Skeleton = rig.Skeleton;
        e.Anim = rig.Anim;
        AttachRigParts(e);
        e.AnimActive = true;
        e.Rate = AnimationRate.Full;
        e.AnimAccum = 0;
        e.TierStale = true;
        e.HitFxBox = null;
        if (e.Anim != null) SyncRigFromMotion(e.Anim, e, now);
        if (e.Alpha < 1f) StealthSetBodyAlpha(e.Body, e.Alpha);
        if (e.IsGm) ApplyGmFx(e.Id, Net.I.GmFxVisible(e.Id, e.IsGm));
    }

    private void AttachRigParts(Ent e)
    {
        if (e.Pooled is { } rig)
        {
            e.DefaultParts = rig.Defaults;
            e.Flinch = rig.Flinch;
        }
        else
        {
            e.DefaultParts = CapturePartDefaults(e.Body);
            e.Flinch = e.IsNpc ? null : Flinch.Attach(e.Body);
        }
        if (e.Statue)
            GraftEquipment(e.Body, e.Race, e.Face, e.Gear, e.Hair, hideHelmet: false, e.Pooled?.Parts);
        else if (!e.IsNpc)
        {
            GraftEquipment(e.Body, e.Race, e.Face, e.Gear, e.Hair, e.HelmetHidden, e.Pooled?.Parts);
            DressCape(e.Body, e.CapeId, e.CapeR, e.CapeG, e.CapeB, e.IsGm, e.Race);
        }
        AttachWeapons(e.Body, e.Gear, e.NpcType, e.NpcId);
        if (e.IsNpc && !e.Statue)
        {
            AttachCharacterFxPlugs(e.Body, _mobIndex != null && _mobIndex.TryGetValue(e.ModelId, out var stem) ? stem : "");
        }
        else if (!e.IsNpc)
        {
            AttachClanGauntlet(e.Body, e.Race, e.ClanGrade, e.ClanRanking);
            e.WingAnims = AttachWings(e.Body, e.Gear, e.Race, _zone, scenes: SceneAt);
            e.WingsActive = true;
            Array.Clear(e.WingClips);
            AttachHandFx(e.Body, e.Gear, e.Race, _zone);
            e.Hover = e.Sitting ? ResolveHoverClips(e.Body, e.Anim) : null;
        }
        e.RenderDistance = -1f;
        RefreshEntityRenderCost(e);
        MergeRigParts(e);
    }

    private void DemoteEntity(Ent e)
    {
        double now = Now();
        Cape.On(e.Body)?.Remove();
        if (e.Anim != null) SyncMotionFromRig(e.Anim, e, now);
        if (e.WingAnims != null)
            foreach (var wing in e.WingAnims) ForgetAnimations(wing);
        foreach (var child in e.Body.Kids())
            if (child is WeaponTrail or ItemShineLight) child.QueueFree();
        if (e.Pooled != null) ReleaseRig(e);
        else if (e.Rig != null && GodotObject.IsInstanceValid(e.Rig))
        {
            ForgetAnimations(e.Anim);
            e.Rig.QueueFree();
        }
        SetVisual(e, EntityVisual.Crowd, now);
        e.Rig = null;
        e.Anim = null;
        e.Skeleton = null;
        e.Flinch = null;
        e.WingAnims = null;
        e.Hover = null;
        e.DefaultParts = new();
        e.HitFxBox = ScaledBounds(e.CrowdModel!, e.Scale);
        if (e.IsGm)
        {
            SetGmAura(e.Body, false);
            ApplyGmFx(e.Id, Net.I.GmFxVisible(e.Id, e.IsGm));
        }
    }

    private void WriteCrowdPose(Ent e, double now, Span<float> poses, float camDist2, float renderDist, bool inView)
    {
        float reach = renderDist + e.BoundRadius;
        if (!EntityVisualRules.CrowdPoseShown(e.Facts, StealthCullAlpha, camDist2, reach * reach))
        {
            if (!e.CrowdPosed) return;
            CrowdPacking.Hide(poses, e.CrowdSlot);
            e.CrowdPosed = false;
            return;
        }
        var pose = new CrowdPose
        {
            Position = e.Pos,
            YawRadians = Mathf.DegToRad(e.Yaw),
            Scale = e.Scale,
            CullRadius = e.BoundRadius,
            CullCenterY = e.HitFxBox is { } box ? box.GetCenter().Y : 0f,
            Alpha = e.Alpha,
        };
        CrowdPacking.WritePlacement(poses, e.CrowdSlot, pose);
        if (e.CrowdPosed && !EntityVisualRules.PoseSampleDue(camDist2, inView, now - e.CrowdSampledAt)) return;
        var model = e.CrowdModel!;
        var sample = e.Motion.Sample(now);
        var a = model.Pick(sample.A, sample.TimeA);
        e.CrowdFrame = a.Frame;
        e.CrowdSampledAt = now;
        CrowdPacking.WriteFrames(poses, e.CrowdSlot, a,
            sample.Blending ? model.Pick(sample.B, sample.TimeB).Frame : a.Frame,
            sample.Blending ? sample.WeightB : 0f);
        e.CrowdPosed = true;
    }

    private void SubmitCrowd(Vector3 eye)
    {
        if (_crowd == null || _camera == null) return;
        double now = Now();
        RenderingServer.GlobalShaderParameterSet(CrowdShineGlobal, ShineEnvelopes(now));
        var view = _camera.GlobalTransform;
        var projection = _camera.GetCameraProjection();
        for (int k = 0; k < CrowdFrustumPlanes.Length; k++)
            _crowdFrustum[k] = view * projection.GetProjectionPlane(CrowdFrustumPlanes[k]);
        _crowd.Submit(eye, _crowdFrustum, CrowdSettings.CharacterDistance);
    }

    private static Vector4 ShineEnvelopes(double now)
    {
        var shine = new Vector4();
        for (int level = 1; level < CrowdPacking.ShineLevels; level++)
            shine[level - 1] = ItemShine.Envelope(level, now, partIndex: 0);
        return shine;
    }

    private void SyncCrowdBody(Ent e, double now)
    {
        if ((e.BodyCarried > 0 || now < e.BodyFollowUntil || e.Id == _selectedId
             || CrowdTiering.BodySweepDue(e.Id, _entityFrame)) && BodyDrifted(e))
            FlushBody(e, now);
    }
}
