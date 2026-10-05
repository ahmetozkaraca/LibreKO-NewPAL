using System;
using System.Collections.Generic;
using Godot;
using LibreKO.Crowd;

namespace LibreKO;

public partial class World
{
    private const string MapObjectStem = "(map object)";
    private const string CapsuleStem = "(capsule fallback)";
    private const string ModelStemFallback = "(model)";
    private const string RaceRigStem = "(race rig)";
    private const string CrowdRigStem = "(crowd rig)";
    private const string StatueStem = "(ranker statue)";
    private const string ModelExtension = ".glb";
    private const string NpcLabel = "NPC";
    private const string PlayerLabel = "Player";
    private const float SpawnDirToYaw = 2f;
    private const float KoFacing = 180f;
    private const int SpawnYawSpread = 137;
    private const float FullTurn = 360f;
    private const float SizePercent = 100f;
    private const int ReapPerFrame = 8;

    private Node3D _entities = null!;
    private readonly Dictionary<int, Ent> _ents = new();
    private readonly SpawnQueue<PendingSpawn> _spawnQueue = new();
    private readonly DespawnGrace<Ent> _parked = new();
    private readonly List<Ent> _parkedExpired = new();
    private readonly System.Diagnostics.Stopwatch _spawnWatch = new();
    private readonly FrameWork _frameWork = new();
    private Func<PendingSpawn, float>? _spawnDistance;
    private Func<int, PendingSpawn, bool>? _spawnTake;
    private Func<double>? _spawnElapsed;
    private float _spawnFocusX, _spawnFocusZ;

    private void OnSpawn(EntitySnapshot info)
    {
        if (info.Id == _myId)
        {
            if (_selfPersonalRank == info.PersonalRank) return;
            _selfPersonalRank = info.PersonalRank;
            RefreshRankAuraFor(_myId, _stealthIds.Contains(_myId));
            return;
        }
        if (info.IsNpc && info.ObjectType != 0) NoteGateState(info.X, info.Z, info.GateOpen != 0);

        if (_ents.TryGetValue(info.Id, out var existing))
        {
            RelistEntity(existing, info);
            return;
        }

        if (_parked.TryReclaim(info.Id, out var parked))
        {
            if (LookMatches(parked, info))
            {
                ReviveEntity(parked, info);
                return;
            }
            DisposeEntity(parked);
        }

        _spawnQueue.Add(info.Id, new PendingSpawn(info));
    }

    private void RelistEntity(Ent existing, EntitySnapshot info)
    {
        if (info.IsNpc && info.ObjectType == 0)
            ApplyPlainNpcBridgeState(existing, info.GateOpen);

        var rp = EntitySpot(info, existing.Statue, existing.Lift, out existing.Grounded);
        float jump = existing.Pos.DistanceTo(rp);
        if (existing.Dead || info.Dead || jump > TeleportSnap || jump < MoveArriveEps)
        {
            SetEntityPosition(existing, rp);
            existing.Speed = 0f;
        }
        else existing.Speed = Mathf.Max(jump / RelistGlideSeconds, MinRelistSpeed);
        existing.Target = rp;
        existing.HasTarget = true;
        existing.KoX = info.X; existing.KoZ = info.Z; existing.KoY = info.Y;
        if (existing.Attackable != info.Attackable)
        {
            existing.Attackable = info.Attackable;
            RefreshEntityCollision(existing);
        }
        if (!info.IsNpc)
        {
            if (info.Sitting) _sittingIds.Add(info.Id); else _sittingIds.Remove(info.Id);
            ApplyEntitySitVisual(existing, info.Sitting);
            ApplyEntityCombatStance(existing, _stanceIds.Contains(info.Id));
            if (info.Gathering) BeginRemoteGather(info.Id, info.GatherFishing);
            else if (existing.Gathering) EndRemoteGather(info.Id);
            existing.PersonalRank = info.PersonalRank;
            RefreshRankAuraFor(info.Id, _stealthIds.Contains(info.Id));
        }
        if (info.Dead) LayOutCorpse(existing);
        else if (existing.Dead)
        {
            RaiseEntity(existing, restoreHp: true);
            RefreshEntityCollision(existing);
        }
    }

    private void ProcessSpawnQueue()
    {
        double now = Now();
        ReapParked(now);
        PollSceneLoads();
        ProcessPendingRedress();
        _frameWork.BeginFrame(_spawnQueue.Count + _promotions.Count);
        if (_spawnQueue.Count == 0) return;
        (_spawnFocusX, _spawnFocusZ) = WorldToKo(_camera != null ? _camera.GlobalPosition : _self.Position);
        _spawnWatch.Restart();
        _spawnQueue.Drain(
            _spawnDistance ??= SpawnDistanceSq,
            _spawnTake ??= TakeSpawn,
            _spawnElapsed ??= SpawnElapsedMs,
            _frameWork.Remaining);
        _frameWork.Spend(_spawnWatch.Elapsed.TotalMilliseconds);
    }

    private float SpawnDistanceSq(PendingSpawn pending)
    {
        float dx = pending.Info.X - _spawnFocusX, dz = pending.Info.Z - _spawnFocusZ;
        return dx * dx + dz * dz;
    }

    private double SpawnElapsedMs() => _spawnWatch.Elapsed.TotalMilliseconds;

    private bool TakeSpawn(int id, PendingSpawn pending)
    {
        if (_ents.ContainsKey(id)) return true;
        pending.Paths ??= SpawnPaths(pending.Info);
        if (!ScenesReady(pending.Paths) || (!NodeOnly(pending.Info) && CrowdPending(pending.Info))) return false;
        BuildEntity(pending.Info);
        return true;
    }

    private void BuildEntity(EntitySnapshot info)
    {
        var label = EntityLabel(info);
        bool statue = IsStatue(info);

        var watch = Diag.Watch();
        bool mapObject = info.ObjectType == NpcTypes.ObjectType.MapObject;
        var loadWatch = Diag.Watch();
        PackedScene? scene = mapObject ? null
            : info.IsNpc && !statue ? ResolveMobScene(info.ModelId)
                                    : ResolvePlayerScene(info.Race);
        Diag.Slow($"model load {label} model={info.ModelId} race={info.Race}", loadWatch);
        float lift = scene != null || mapObject ? 0f : CapsuleHalf;
        var pos = EntitySpot(info, statue, lift, out bool grounded);
        if (scene != null && !NodeOnly(info) && TryBuildCrowdEntity(info, scene, label, pos, grounded))
        {
            Diag.Slow($"crowd entity {label} model={info.ModelId} npc={info.IsNpc}", watch);
            return;
        }

        Node3D body;
        AnimationPlayer? anim = null;
        if (scene != null)
            (body, anim) = statue
                ? MakeAnimatedEntity(scene, StatueOverheadName, RankerStatue.Scale)
                : MakeAnimatedEntity(scene, label, ScaleOf(info));
        else if (mapObject)
            body = MakeMapObjectEntity(label);
        else
            body = MakeEntity(ColorFor(info), label);

        body.Position = pos;
        float spawnYaw = SpawnYaw(info);
        if (scene != null)
            body.RotationDegrees = new Vector3(0, spawnYaw, 0);
        _entities.AddChild(body);

        string modelStem = mapObject ? MapObjectStem
            : scene == null ? CapsuleStem
            : statue ? StatueStem
            : info.IsNpc ? (_mobIndex != null && _mobIndex.TryGetValue(info.ModelId, out var ms) ? ms + ModelExtension : ModelStemFallback)
            : RaceRigStem;
        var ent = NewEnt(info, body, pos, grounded, lift, scene != null ? spawnYaw : 0f, modelStem);
        SetVisual(ent, EntityVisual.Node);
        ent.Anim = anim;
        if (scene != null)
        {
            ent.Skeleton = body.FindFirst<Skeleton3D>();
            AttachRigParts(ent);
        }
        else RefreshEntityRenderCost(ent);
        (ent.Radius, ent.BoundRadius) = RadiiOf(BodyBounds(body));
        _ents[info.Id] = ent;
        _anchors.Bodies[body] = ent;
        FinishEntity(ent, info, body);
        Diag.Slow($"entity {label} model={info.ModelId} npc={info.IsNpc}", watch);
    }

    private static float ScaleOf(EntitySnapshot info) => info.Size > 0 ? info.Size / SizePercent : 1f;

    private static bool IsStatue(EntitySnapshot info) => info.IsNpc && RankerStatue.Is(info.NpcType);

    private static bool NodeOnly(EntitySnapshot info) =>
        IsStatue(info) || IsBreakableGate(info) || (info.IsNpc && info.ObjectType == 0 && info.GateOpen != 0);

    private Vector3 EntitySpot(EntitySnapshot info, bool statue, float lift, out bool grounded)
    {
        if (!statue) return GroundFor(info.X, info.Z, info.Y, lift, out grounded);
        grounded = true;
        return StatueSpot(info.X, info.Z, info.Y);
    }

    private static Ent NewEnt(EntitySnapshot info, Node3D body, Vector3 pos, bool grounded, float lift, float yaw,
                              string modelStem)
    {
        int lodSlot = (int)((uint)info.Id % EntityLod.PassSlots);
        return new Ent
        {
            Id = info.Id, Body = body,
            Pos = pos, Yaw = yaw,
            FlushedPos = pos, FlushedYaw = yaw,
            Target = pos, HasTarget = true, Grounded = grounded, Speed = 0f, Lift = lift,
            KoX = info.X, KoZ = info.Z, KoY = info.Y,
            IsNpc = info.IsNpc, IsMonster = info.IsMonster, Statue = IsStatue(info), Attackable = info.Attackable,
            ObjectType = info.ObjectType,
            Name = EntityLabel(info), Level = info.Level,
            ModelId = info.ModelId, Size = info.Size, Nation = info.Nation,
            NpcId = info.NpcId, NpcType = info.NpcType,
            Race = info.Race, Face = info.Face, Hair = info.Hair,
            CapeId = info.CapeId, CapeR = info.CapeR, CapeG = info.CapeG, CapeB = info.CapeB,
            KnightsId = info.KnightsId, ClanGrade = info.ClanGrade, ClanRanking = info.ClanRanking,
            IsGm = info.IsGm, HelmetHidden = info.HelmetHidden, PersonalRank = info.PersonalRank,
            Gear = info.Gear.Length > 0 ? (int[])info.Gear.Clone() : System.Array.Empty<int>(),
            SpawnX = info.X, SpawnZ = info.Z, SpawnY = info.Y, SpawnDir = info.Dir,
            ModelStem = modelStem, TargetYaw = yaw,
            LodSlot = lodSlot,
            AnimAccum = EntityLod.ThrottledStep * lodSlot / EntityLod.PassSlots,
        };
    }

    private void FinishEntity(Ent ent, EntitySnapshot info, Node3D body)
    {
        ApplyGmFx(info.Id, Net.I.GmFxVisible(info.Id, info.IsGm));
        if (IsBreakableGate(info)) ent.GateBlocker = AttachGateBlocker(body);
        RefreshEntityCollision(ent);
        if (info.IsNpc && info.ObjectType == 0)
            ApplyPlainNpcBridgeState(ent, info.GateOpen);

        if (!info.IsNpc)
        {
            ent.TargetYaw = KoFacing - info.Dir;
            SetEntityYaw(ent, ent.TargetYaw);
            ApplySnapshotFlags(ent, info);
            if (ent.Sitting) ent.Hover = ResolveHoverClips(body, ent.Anim);
        }
        var nameLabel = body.FindFirst<Label3D>();
        if (nameLabel != null)
        {
            nameLabel.Modulate = NameColor(info);
            nameLabel.Visible = false;
            ent.OriginalTagY = nameLabel.Position.Y;
            if (ent.Sitting || _stalls.ContainsKey(info.Id))
                nameLabel.Position = new Vector3(nameLabel.Position.X, SittingNameTagHeight, nameLabel.Position.Z);
            ent.NameTag = nameLabel;
            ent.Plate = new PlateStack(nameLabel);
            ent.Plate.SetClan(info.ClanName);
            ent.Plate.SetTitle(TitleTextOf(info.TitleId));
        }
        ent.RoleFx = SpawnNpcRoleFx(ent);
        if (info.Invisible) StealthOnSpawn(info.Id, info.Invisibility);
        if (!info.IsNpc) RefreshRankAuraFor(info.Id, _stealthIds.Contains(info.Id));
        if (info.Dead) LayOutCorpse(ent);
        else PlayClip(ent, IdleState, Now());
        if (ent.Gathering && !info.Dead) BeginRemoteGather(info.Id, ent.GatherFishing);
        RefreshNpcQuestMarker(ent);
        AttachPendingStall(info.Id);
        if (ent.Statue) AttachStatuePlaque(body, info.Name, info.X, info.Z, info.Y);
    }

    private void ApplySnapshotFlags(Ent e, EntitySnapshot info)
    {
        if (info.Sitting) _sittingIds.Add(info.Id);
        e.Sitting = _sittingIds.Contains(info.Id);
        e.CombatStance = _stanceIds.Contains(info.Id);
        e.Gathering = info.Gathering;
        e.GatherFishing = info.GatherFishing;
    }

    private static string EntityLabel(EntitySnapshot info) =>
        info.Name.Length > 0 ? info.Name : (info.IsNpc ? NpcLabel : PlayerLabel);

    private static float SpawnYaw(EntitySnapshot info) =>
        info.Dir != 0 ? KoFacing - SpawnDirToYaw * info.Dir : (info.Id * SpawnYawSpread) % FullTurn;

    public List<string> MapObjectReport()
    {
        var lines = new List<string>();
        foreach (var kv in _ents)
        {
            var e = kv.Value;
            if (!e.IsNpc || e.ModelStem != MapObjectStem) continue;
            lines.Add($"MAPOBJECT id={kv.Key} proto={e.NpcId} model={e.ModelId} " +
                      $"tNpc={e.NpcType} hit={e.Attackable} \"{e.Name}\"");
        }
        if (lines.Count == 0) lines.Add("MAPOBJECT none in range");
        return lines;
    }

    private void OnOut(int id)
    {
        _spawnQueue.Remove(id);
        bool redressPending = _pendingRedress.Remove(id);
        if (!_ents.Remove(id, out var e)) return;
        StateVisualForgetEntity(id);
        StealthForgetEntity(id);
        SkillFxForgetEntity(id);
        _remoteCastingSkill.Remove(id);
        bool hasStall = _stalls.ContainsKey(id);
        ForgetStall(id);
        EndRemoteGather(id);
        if (hasStall || redressPending || e.RigAnim != null || e.Transformed || e.BridgeFloor != null
            || e.GateBlocker != null)
        {
            DisposeEntity(e);
            return;
        }
        e.Parked = true;
        if (_crowd != null && e.CrowdSlot >= 0) CrowdPacking.Hide(_crowd.Entities, e.CrowdSlot);
        e.CrowdPosed = false;
        e.Body.ProcessMode = ProcessModeEnum.Disabled;
        RefreshBodyVisible(e);
        _parked.Park(id, e, Now());
    }

    private void ReapParked(double now)
    {
        if (_parked.Count == 0) return;
        _parkedExpired.Clear();
        _parked.TakeExpired(now, _parkedExpired, ReapPerFrame);
        foreach (var e in _parkedExpired) DisposeEntity(e);
    }

    private void DisposeEntity(Ent e)
    {
        if (e.BridgeFloor != null && GodotObject.IsInstanceValid(e.BridgeFloor)) e.BridgeFloor.QueueFree();
        ReleaseCrowd(e);
        _anchors.Bodies.Remove(e.Body);
        if (e.Pooled != null && !e.Transformed && GodotObject.IsInstanceValid(e.Body))
        {
            ReleaseRig(e);
            e.Anim = null;
            e.Rig = null;
        }
        ForgetAnimations(e.Anim);
        ForgetAnimations(e.RigAnim);
        if (e.WingAnims != null)
            foreach (var wing in e.WingAnims) ForgetAnimations(wing);
        if (GodotObject.IsInstanceValid(e.Body)) e.Body.QueueFree();
    }

    private static bool LookMatches(Ent e, EntitySnapshot info) =>
        e.IsNpc == info.IsNpc && e.ModelId == info.ModelId && e.Race == info.Race && e.Size == info.Size
        && e.Face == info.Face && e.Hair == info.Hair && e.NpcId == info.NpcId && e.NpcType == info.NpcType
        && e.HelmetHidden == info.HelmetHidden && e.IsGm == info.IsGm && e.ClanGrade == info.ClanGrade
        && e.ClanRanking == info.ClanRanking
        && (e.ModelStem == MapObjectStem) == (info.ObjectType == NpcTypes.ObjectType.MapObject)
        && e.Name == EntityLabel(info)
        && e.Gear.AsSpan().SequenceEqual(info.Gear);

    private void ReviveEntity(Ent e, EntitySnapshot info)
    {
        e.Parked = false;
        e.Body.ProcessMode = ProcessModeEnum.Inherit;
        _ents[info.Id] = e;
        ApplyEntityAlpha(e, 1f);
        RefreshBodyVisible(e);

        var pos = EntitySpot(info, e.Statue, e.Lift, out e.Grounded);
        SetEntityPosition(e, pos);
        e.Target = pos;
        e.HasTarget = true;
        e.Speed = 0f;
        e.KoX = info.X; e.KoZ = info.Z; e.KoY = info.Y;
        e.SpawnX = info.X; e.SpawnZ = info.Z; e.SpawnY = info.Y; e.SpawnDir = info.Dir;
        e.Attackable = info.Attackable;
        e.Level = info.Level;
        e.Nation = info.Nation;
        e.KnightsId = info.KnightsId;
        e.PersonalRank = info.PersonalRank;
        e.TargetYaw = info.IsNpc ? SpawnYaw(info) : KoFacing - info.Dir;
        SetEntityYaw(e, e.TargetYaw);
        if (e.NameTag != null) e.NameTag.Modulate = NameColor(info);
        e.Plate?.Refresh();
        e.Plate?.SetClan(info.ClanName);
        e.Plate?.SetTitle(TitleTextOf(info.TitleId));
        if (!info.IsNpc)
        {
            ApplySnapshotFlags(e, info);
            if (e.CapeId != info.CapeId || e.CapeR != info.CapeR || e.CapeG != info.CapeG || e.CapeB != info.CapeB)
            {
                e.CapeId = info.CapeId; e.CapeR = info.CapeR; e.CapeG = info.CapeG; e.CapeB = info.CapeB;
                if (NodeVisual(e)) DressEntityCape(e.Body, info);
            }
        }

        RaiseEntity(e, restoreHp: e.Dead);
        e.Flinch?.Stop();
        RefreshEntityCollision(e);
        ApplyGmFx(info.Id, Net.I.GmFxVisible(info.Id, info.IsGm));
        if (info.Invisible) StealthOnSpawn(info.Id, info.Invisibility);
        if (!info.IsNpc) RefreshRankAuraFor(info.Id, _stealthIds.Contains(info.Id));
        if (info.Dead) LayOutCorpse(e);
        else PlayClip(e, IdleState, Now());
        if (e.Gathering && !info.Dead) BeginRemoteGather(info.Id, e.GatherFishing);
        RefreshNpcQuestMarker(e);
        AttachPendingStall(info.Id);
    }

    private static void RefreshBodyVisible(Ent e)
    {
        bool shown = !e.Parked && e.Alpha >= StealthCullAlpha;
        if (e.Body.Visible != shown) e.Body.Visible = shown;
    }
}
