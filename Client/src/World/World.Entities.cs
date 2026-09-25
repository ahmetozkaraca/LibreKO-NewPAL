using System;
using System.Collections.Generic;
using Godot;
using LibreKO.Crowd;

namespace LibreKO;

public partial class World
{
    private const float RunThreshold = 3.0f;
    private const double AnimBlend = 0.2;
    private const float TeleportSnap = 30.0f;
    private const float MoveArriveEps = 0.02f;
    private const float FloorProbeRange = 50f;
    private const string MapObjectStem = "(map object)";

    private sealed class Ent
    {
        public int Id;
        public Node3D Body = null!;
        public Node3D? Rig;
        public Skeleton3D? Skeleton;
        public Label3D? NameTag;
        public PlateStack? Plate;
        public Node3D? IndicatorFx;
        public string IndicatorName = "";
        public Node3D? RoleFx;
        public AnimationPlayer? Anim;
        public AnimationPlayer? RigAnim;
        public Flinch? Flinch;
        public string? Clip;
        public AnimationPlayer?[]? WingAnims;
        public string?[] WingClips = new string?[WingSlotCount];
        public double ActionUntil;
        public int ActionRank;
        public int ActionAnim = NoActionAnim;
        public string? ActionClip;
        public bool Gathering;
        public bool GatherFishing;
        public double CombatStanceUntil;
        public bool CombatStance;
        public bool Dead;
        public double CorpseRemoveAt;
        public double LastMoveAt;
        public Vector3 Pos;
        public float Yaw;
        public Vector3 Target;
        public bool HasTarget;
        public bool Grounded;
        public float Speed;
        public float Lift;
        public float KoX, KoZ, KoY;
        public bool IsNpc, IsMonster;
        public bool Attackable;
        public float TargetYaw;
        public bool Backwards;
        public bool Sitting;
        public Aabb? HitFxBox;
        public float Radius = 0.9f;
        public float BoundRadius = 1.0f;
        public string Name = "";
        public int Level;
        public int Hp, MaxHp;
        public int ModelId, Size, Nation, NpcId, NpcType;
        public int Race, Face, Hair;
        public int CapeId, CapeR, CapeG, CapeB, KnightsId, ClanGrade;
        public bool IsGm;
        public bool HelmetHidden;
        public int[] Gear = System.Array.Empty<int>();
        public Dictionary<int, (Mesh? Mesh, Skin? Skin)> DefaultParts = new();
        public float SpawnX, SpawnZ, SpawnY, SpawnDir;
        public string ModelStem = "";
        public AnimationRate Rate;
        public bool AnimActive = true;
        public bool WingsActive = true;
        public AttachmentTier Tier;
        public bool TierStale;
        public int LodSlot;
        public float Alpha = 1f;
        public bool Parked;
        public string? StepClip;
        public int StepPlays;
        public double StepPos;
        public int StepPhase;
        public int StrikeTarget = -1;
        public double AnimAccum;
        public float Scale = 1f;
        public CrowdModel? CrowdModel;
        public int CrowdSlot = -1;
        public readonly List<int> CrowdBuckets = new();
        public readonly CrowdAnimator Motion = new();
        public int CrowdFrame = -1;
        public bool WantDetailed;
        public bool BodyStale;
        public int BodyCarried;
        public bool Transformed;
        public string[]? RigPaths;
        public bool RenderShadows;
        public float RenderDistance = -1f;
        public double BodyFollowUntil;
        public double TierChangedAt = double.NegativeInfinity;

        public bool AnimPaused => Rate == AnimationRate.Paused;
    }

    private sealed class PendingSpawn
    {
        public PendingSpawn(EntitySnapshot info) => Info = info;

        public EntitySnapshot Info { get; }
        public string[]? Paths;
    }

    private Node3D _entities = null!;
    private readonly Dictionary<int, Ent> _ents = new();
    private readonly SpawnQueue<PendingSpawn> _spawnQueue = new();
    private readonly DespawnGrace<Ent> _parked = new();
    private readonly List<Ent> _parkedExpired = new();
    private readonly Dictionary<int, string[]> _pendingRedress = new();
    private readonly List<int> _redressReady = new();
    private readonly System.Diagnostics.Stopwatch _spawnWatch = new();
    private Func<PendingSpawn, float>? _spawnDistance;
    private Func<int, PendingSpawn, bool>? _spawnTake;
    private Func<double>? _spawnElapsed;
    private float _spawnFocusX, _spawnFocusZ;
    private ulong _entityFrame;

    private void OnSpawn(EntitySnapshot info)
    {
        if (info.Id == _myId)
            return;

        if (_ents.TryGetValue(info.Id, out var existing))
        {
            var rp = GroundFor(info.X, info.Z, info.Y, existing.Lift, out existing.Grounded);
            float jump = existing.Pos.DistanceTo(rp);
            if (existing.Dead || info.Dead || jump > TeleportSnap || jump < MoveArriveEps)
            {
                SetEntityPosition(existing, rp);
                existing.Speed = 0f;
            }
            else existing.Speed = Mathf.Max(jump / RelistGlideSeconds, 1f);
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
            }
            if (info.Dead) LayOutCorpse(existing);
            else if (existing.Dead)
            {
                existing.Dead = false;
                existing.CorpseRemoveAt = 0;
                existing.ActionUntil = 0; existing.ActionRank = 0;
                existing.ActionClip = null; existing.Clip = null;
                existing.Hp = existing.MaxHp;
                RefreshEntityCollision(existing);
            }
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

    private void ProcessSpawnQueue()
    {
        double now = Now();
        ReapParked(now);
        PollSceneLoads();
        ProcessPendingRedress();
        if (_spawnQueue.Count == 0) return;
        (_spawnFocusX, _spawnFocusZ) = WorldToKo(_camera != null ? _camera.GlobalPosition : _self.Position);
        _spawnWatch.Restart();
        _spawnQueue.Drain(
            _spawnDistance ??= SpawnDistanceSq,
            _spawnTake ??= TakeSpawn,
            _spawnElapsed ??= SpawnElapsedMs);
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
        if (!ScenesReady(pending.Paths) || CrowdPending(pending.Info)) return false;
        BuildEntity(pending.Info);
        return true;
    }

    private void BuildEntity(EntitySnapshot info)
    {
        var label = EntityLabel(info);

        var watch = Diag.Watch();
        bool mapObject = info.ObjectType == NpcTypes.ObjectType.MapObject;
        var loadWatch = Diag.Watch();
        PackedScene? scene = mapObject ? null
            : info.IsNpc ? ResolveMobScene(info.ModelId)
                         : ResolvePlayerScene(info.Race);
        Diag.Slow($"model load {label} model={info.ModelId} race={info.Race}", loadWatch);
        float lift = scene != null || mapObject ? 0f : CapsuleHalf;
        var pos = GroundFor(info.X, info.Z, info.Y, lift, out bool grounded);
        if (scene != null && TryBuildCrowdEntity(info, scene, label, pos, grounded))
        {
            Diag.Slow($"crowd entity {label} model={info.ModelId} npc={info.IsNpc}", watch);
            return;
        }

        Node3D body;
        AnimationPlayer? anim = null;
        if (scene != null)
            (body, anim) = MakeAnimatedEntity(scene, label, info.Size > 0 ? info.Size / 100f : 1f);
        else if (mapObject)
            body = MakeMapObjectEntity(label);
        else
            body = MakeEntity(ColorFor(info), label);

        body.Position = pos;
        float spawnYaw = SpawnYaw(info);
        if (scene != null)
            body.RotationDegrees = new Vector3(0, spawnYaw, 0);
        _entities.AddChild(body);
        Dictionary<int, (Mesh? Mesh, Skin? Skin)> defaultParts = new();
        AnimationPlayer?[]? wingAnims = null;
        Flinch? flinch = null;
        if (scene != null)
        {
            defaultParts = CapturePartDefaults(body);
            if (!info.IsNpc)
            {
                flinch = Flinch.Attach(body);
                GraftEquipment(body, info.Race, info.Face, info.Gear, info.Hair, info.HelmetHidden);
                DressEntityCape(body, info);
            }
            AttachWeapons(body, info.Gear, info.NpcType, info.NpcId);
            if (!info.IsNpc) AttachClanGauntlet(body, info.Race, info.ClanGrade);
            if (info.IsNpc)
            {
                string fxStem = _mobIndex != null && _mobIndex.TryGetValue(info.ModelId, out var fs)
                    ? fs : "";
                AttachCharacterFxPlugs(body, fxStem);
            }
            else
            {
                wingAnims = AttachWings(body, info.Gear, info.Race, _zone, scenes: SceneAt);
                AttachHandFx(body, info.Gear, info.Race, _zone);
            }
        }
        ApplyEntityRenderCost(body, ShadowsFor(info.Id));

        string modelStem = mapObject ? MapObjectStem
            : scene == null ? "(capsule fallback)"
            : info.IsNpc ? (_mobIndex != null && _mobIndex.TryGetValue(info.ModelId, out var ms) ? ms + ".glb" : "(model)")
            : "(race rig)";
        var ent = NewEnt(info, body, pos, grounded, lift, scene != null ? spawnYaw : 0f, modelStem);
        (ent.Radius, ent.BoundRadius) = RadiiOf(BodyBounds(body));
        ent.Anim = anim;
        ent.WingAnims = wingAnims;
        ent.Flinch = flinch;
        ent.Skeleton = scene != null ? FindFirst<Skeleton3D>(body) : null;
        ent.DefaultParts = defaultParts;
        _ents[info.Id] = ent;
        _anchors.Bodies[body] = ent;
        FinishEntity(ent, info, body);
        Diag.Slow($"entity {label} model={info.ModelId} npc={info.IsNpc}", watch);
    }

    private static Ent NewEnt(EntitySnapshot info, Node3D body, Vector3 pos, bool grounded, float lift, float yaw,
                              string modelStem)
    {
        int lodSlot = (int)((uint)info.Id % EntityLod.PassSlots);
        return new Ent
        {
            Id = info.Id, Body = body,
            Pos = pos, Yaw = yaw,
            Target = pos, HasTarget = true, Grounded = grounded, Speed = 0f, Lift = lift,
            KoX = info.X, KoZ = info.Z, KoY = info.Y,
            IsNpc = info.IsNpc, IsMonster = info.IsMonster, Attackable = info.Attackable,
            Name = EntityLabel(info), Level = info.Level,
            ModelId = info.ModelId, Size = info.Size, Nation = info.Nation,
            NpcId = info.NpcId, NpcType = info.NpcType,
            Race = info.Race, Face = info.Face, Hair = info.Hair,
            CapeId = info.CapeId, CapeR = info.CapeR, CapeG = info.CapeG, CapeB = info.CapeB,
            KnightsId = info.KnightsId, ClanGrade = info.ClanGrade,
            IsGm = info.IsGm, HelmetHidden = info.HelmetHidden,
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
        RefreshEntityCollision(ent);
        if (!info.IsNpc)
        {
            ent.TargetYaw = 180f - info.Dir;
            SetEntityYaw(ent, ent.TargetYaw);
            if (info.Sitting) _sittingIds.Add(info.Id);
            ent.Sitting = _sittingIds.Contains(info.Id);
            ent.CombatStance = _stanceIds.Contains(info.Id);
            ent.Gathering = info.Gathering;
            ent.GatherFishing = info.GatherFishing;
        }
        var nameLabel = FindFirst<Label3D>(body);
        if (nameLabel != null)
        {
            nameLabel.Modulate = NameColor(info);
            nameLabel.Visible = false;
            ent.NameTag = nameLabel;
            ent.Plate = new PlateStack(nameLabel);
            ent.Plate.SetClan(info.ClanName);
            ent.Plate.SetTitle(TitleTextOf(info.TitleId));
        }
        ent.RoleFx = SpawnNpcRoleFx(ent);
        if (info.Invisible) StealthOnSpawn(info.Id);
        if (info.Dead) LayOutCorpse(ent);
        else PlayClip(ent, "idle", Now());
        if (ent.Gathering && !info.Dead) BeginRemoteGather(info.Id, ent.GatherFishing);
        RefreshNpcQuestMarker(ent);
        AttachPendingStall(info.Id);
    }

    private static string EntityLabel(EntitySnapshot info) =>
        info.Name.Length > 0 ? info.Name : (info.IsNpc ? "NPC" : "Player");

    private static float SpawnYaw(EntitySnapshot info) =>
        info.Dir != 0 ? 180f - 2f * info.Dir : (info.Id * 137) % 360;

    private void LayOutCorpse(Ent e, bool settled = true)
    {
        e.Dead = true;
        e.HasTarget = false;
        e.Speed = 0f;
        e.CorpseRemoveAt = e.IsNpc ? Now() + CorpseLinger : 0;
        e.Flinch?.Stop();
        if (settled) e.Hp = 0;
        RefreshEntityCollision(e);
        double now = Now();
        var crowd = CrowdDeckOf(e, now);
        double len = e.Anim != null ? PlayActionOn(new PlayerDeck(e.Anim), DeathClips)
            : crowd is { } deck ? PlayActionOn(deck, DeathClips) : 0;
        e.ActionUntil = now + Mathf.Max((float)len, 3.0f);
        e.ActionRank = ActionRankDeath;
        e.ActionClip = "dead";
        if (!settled || len <= 0) return;
        if (e.Anim != null) e.Anim.Advance(len);
        else if (crowd != null) e.Motion.Skip(len);
    }

    public System.Collections.Generic.List<string> MapObjectReport()
    {
        var lines = new System.Collections.Generic.List<string>();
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

    private static bool BlocksMovement(Ent e) =>
        !e.Dead && (e.IsNpc ? e.NpcType == NpcTypes.Scarecrow : e.Attackable);

    private void RefreshEntityCollision(Ent e) => _blockersDue = true;

    private const float MoveFacingEpsSq = 0.04f;
    private const float MoveFacingWarpSq = 900f;
    private const float MovePlaybackSeconds = 1.5f;
    private const float MovePlaybackDamp = 0.85f;
    private const float NpcMovePlaybackSeconds = 0.3f;
    private const float NpcMoveIntervalCap = 1.5f;
    private const float RelistGlideSeconds = 0.5f;

    private const float EntityTurnDegPerSec = 720f;
    private const float EntityTurnSnapDeg = 0.5f;

    private static void CancelEntityPosture(Ent e, double now)
    {
        if (e.ActionRank != ActionRankPosture || now >= e.ActionUntil) return;
        e.ActionUntil = 0;
        e.ActionClip = null;
        e.Clip = null;
    }

    private static void SetEntityPosition(Ent e, Vector3 pos)
    {
        e.Pos = pos;
        e.BodyStale = true;
    }

    private static void SetEntityYaw(Ent e, float yawDegrees)
    {
        e.Yaw = yawDegrees;
        e.BodyStale = true;
    }

    private static void FlushBody(Ent e)
    {
        e.Body.Transform = new Transform3D(Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(e.Yaw), 0f)), e.Pos);
        e.BodyStale = false;
    }

    private static void FaceEntity(Ent e, float yawDegrees, bool immediate)
    {
        e.TargetYaw = yawDegrees;
        if (immediate)
            SetEntityYaw(e, yawDegrees);
    }

    private static void TickEntityFacing(Ent e, float dt)
    {
        float delta = Mathf.RadToDeg(Mathf.AngleDifference(
            Mathf.DegToRad(e.Yaw), Mathf.DegToRad(e.TargetYaw)));
        if (Mathf.Abs(delta) < EntityTurnSnapDeg)
        {
            SetEntityYaw(e, e.TargetYaw);
            return;
        }

        float step = EntityTurnDegPerSec * dt;
        SetEntityYaw(e, e.Yaw + Mathf.Clamp(delta, -step, step));
    }

    private Vector3 GroundFor(float koX, float koZ, float koY, float lift, out bool probed)
    {
        float dx = koX - _myKoX, dz = koZ - _myKoZ;
        probed = dx * dx + dz * dz <= FloorProbeRange * FloorProbeRange;
        return probed ? EntityGroundPos(koX, koZ, koY, lift) : GroundPos(koX, koZ, koY, lift);
    }

    private void RegroundEntity(Ent e)
    {
        var ground = EntityGroundPos(e.KoX, e.KoZ, e.KoY, e.Lift);
        e.Grounded = true;
        if (e.HasTarget) e.Target = ground;
        if (ground != e.Pos) SetEntityPosition(e, ground);
    }

    private void OnMove(int id, float x, float z, float y, float velHint, bool travelling)
    {
        if (id == _myId) return;
        if (!_ents.TryGetValue(id, out var e)) return;
        if (e.Dead)
        {
            e.Dead = false; e.CorpseRemoveAt = 0; e.ActionUntil = 0; e.ActionClip = null; e.Clip = null;
            RefreshEntityCollision(e);
        }

        double now = Now();
        float interval = Mathf.Clamp((float)(now - e.LastMoveAt), NpcMovePlaybackSeconds, NpcMoveIntervalCap);
        e.LastMoveAt = now;

        var dest = GroundFor(x, z, y, e.Lift, out e.Grounded);
        float dxKo = x - e.KoX, dzKo = z - e.KoZ;
        float koMove2 = dxKo * dxKo + dzKo * dzKo;
        if (travelling && koMove2 > MoveFacingEpsSq)
            CancelEntityPosture(e, Now());
        if (travelling && koMove2 > MoveFacingEpsSq && koMove2 < MoveFacingWarpSq)
        {
            bool backwards = velHint < 0f;
            FaceEntity(
                e,
                180f - (backwards ? Coord.KoHeading(-dxKo, -dzKo) : Coord.KoHeading(dxKo, dzKo)),
                immediate: false);
        }

        e.KoX = x; e.KoZ = z; e.KoY = y;

        if (travelling)
            e.Backwards = velHint < 0f;

        if (e.Pos.DistanceTo(dest) > TeleportSnap)
        {
            SetEntityPosition(e, dest);
            e.Target = dest;
            e.HasTarget = true;
            e.Speed = 0f;
            return;
        }

        if (!travelling)
        {
            e.Target = dest;
            e.HasTarget = true;
            return;
        }

        var delta = dest - e.Pos;
        float dist = new Vector2(delta.X, delta.Z).Length();
        e.Target = dest;
        e.HasTarget = true;
        float playback = dist / MovePlaybackSeconds * MovePlaybackDamp;
        if (e.IsNpc && velHint > 0.01f)
            playback = Mathf.Max(velHint, dist / interval);
        e.Speed = Mathf.Abs(velHint) > 0.01f ? playback : 0f;
    }

    private static bool EntityMoving(Ent e) =>
        !e.Dead && e.HasTarget && e.Speed > 0.1f
        && e.Pos.DistanceTo(e.Target) > MoveArriveEps;

    private const float EntityRenderFade = 30f;
    private const int ReapPerFrame = 8;

    private void ReapplyEntityRanges()
    {
        foreach (var e in _ents.Values) RefreshEntityRenderCost(e);
        _parked.ForEach(RefreshEntityRenderCost);
        ApplySelfShadows();
    }

    private static void RefreshEntityRenderCost(Ent e)
    {
        bool shadows = ShadowsFor(e.Id);
        if (!NodeVisual(e) || (shadows == e.RenderShadows && e.RenderDistance == CrowdSettings.CharacterDistance)) return;
        ApplyEntityRenderCost(e.Body, shadows);
        e.RenderShadows = shadows;
        e.RenderDistance = CrowdSettings.CharacterDistance;
    }

    private static bool ShadowsFor(int id) =>
        CrowdSettings.CharacterShadows == ShadowCasters.All
        || (CrowdSettings.CharacterShadows == ShadowCasters.Party && IsPartyMember(id));

    private static void ApplyEntityRenderCost(Node3D body, bool shadows)
    {
        foreach (var mi in FindAll<MeshInstance3D>(body))
        {
            mi.CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            mi.VisibilityRangeEnd = CrowdSettings.CharacterDistance;
            mi.VisibilityRangeEndMargin = EntityRenderFade;
            mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
        }
    }

    private void TickEntities(float dt, double now, Vector3 selfPos, Vector3 camPos, Vector3 camForward)
    {
        _entityFrame++;
        CrowdFrame(now, selfPos);
        float nameDist2 = CrowdSettings.NameplateDistance * CrowdSettings.NameplateDistance;
        float renderDist = CrowdSettings.CharacterDistance;
        var poses = _crowd != null ? _crowd.Entities : Span<float>.Empty;
        int players = 0, detailed = 0, crowd = 0;
        foreach (var e in _ents.Values)
        {
            if (e.HasTarget && e.Speed > 0f && !e.Dead && e.Pos != e.Target)
                SetEntityPosition(e, e.Pos.MoveToward(e.Target, e.Speed * dt));

            if (e.Yaw != e.TargetYaw) TickEntityFacing(e, dt);
            bool nodes = NodeVisual(e);
            if (!e.IsNpc) players++;
            if (nodes) detailed++;
            else crowd++;
            if (e.BodyStale)
            {
                if (nodes) FlushBody(e);
                else SyncCrowdBody(e, now);
            }
            if (e.Anim != null && !GodotObject.IsInstanceValid(e.Anim)) e.Anim = null;

            var toEntity = e.Pos - camPos;
            float camDist2 = toEntity.LengthSquared();
            if (EntityLod.PassDue(e.LodSlot, _entityFrame)) UpdateEntityLod(e, Mathf.Sqrt(camDist2), selfPos);
            UpdateEntityAnimRate(e, camDist2, EntityLod.InView(toEntity, camForward, e.BoundRadius), renderDist);

            if (NeedsAnimEvents(e, now, selfPos)) AudioEntityStepTick(e, now);
            else e.StepClip = null;

            if (e.NameTag != null) UpdateEntityPlate(e, e.Pos.DistanceSquaredTo(selfPos) <= nameDist2);

            bool animates = e.Anim != null ? !e.AnimPaused : InCrowd(e);
            if (animates && !e.Dead && now >= e.ActionUntil)
            {
                if (e.ActionClip != null) { e.ActionClip = null; e.Clip = null; }
                bool moving = EntityMoving(e);
                PlayClip(e, moving
                    ? e.Backwards ? "walk_reverse" : e.Speed >= RunThreshold ? "run" : "walk"
                    : e.Sitting ? "sit" : "idle", now);
            }
            if (e.CrowdSlot >= 0) WriteCrowdPose(e, now, poses);
            if (e.Anim == null || e.AnimPaused || e.Rate == AnimationRate.Full) continue;
            e.AnimAccum += dt;
            if (e.Rate == AnimationRate.OffScreen || e.AnimAccum < EntityLod.ThrottledStep) continue;
            e.Anim.Advance(e.AnimAccum);
            AdvanceWings(e, e.AnimAccum);
            e.AnimAccum = 0;
        }
        BlockerTick(now, selfPos);
        SubmitCrowd();
        CrowdStats.NearbyPlayers = players;
        CrowdStats.DetailedCharacters = detailed;
        CrowdStats.CrowdCharacters = crowd;
    }

    private static void UpdateEntityPlate(Ent e, bool near)
    {
        if (e.Plate == null) return;
        var filter = PlateFilter.Current;
        bool nameShown = PlateRules.ShowsName(PlateRules.KindOf(e.IsNpc, e.IsMonster, e.Attackable), near, filter);
        bool hpShown = near && !e.Dead;
        if (!nameShown && !hpShown) return;
        e.Plate.Drive(e.Pos, e.Alpha >= StealthCullAlpha ? e.Alpha : 0f, nameShown, hpShown);
    }

    private static void UpdateEntityAnimRate(Ent e, float camDist2, bool inView, float renderDist)
    {
        if (e.Anim == null) return;
        var rate = EntityLod.RateFor(camDist2, inView, renderDist, e.Rate);
        if (rate == e.Rate) return;
        if (rate == AnimationRate.Full && e.AnimAccum > 0)
        {
            e.Anim.Advance(e.AnimAccum);
            AdvanceWings(e, e.AnimAccum);
            e.AnimAccum = 0;
        }
        e.Rate = rate;
        SyncAnimActive(e);
    }

    private static void SwapEntityAnim(Ent e, AnimationPlayer? anim)
    {
        e.Anim = anim;
        e.Clip = null;
        e.AnimActive = e.Rate == AnimationRate.Full;
        if (anim != null) anim.Active = e.AnimActive;
    }

    private static void SyncAnimActive(Ent e)
    {
        bool active = e.Rate == AnimationRate.Full;
        if (e.Anim == null || active == e.AnimActive) return;
        e.AnimActive = active;
        e.Anim.Active = active;
    }

    private void UpdateEntityLod(Ent e, float camDist, Vector3 selfPos)
    {
        var tier = EntityLod.TierFor(camDist, e.Tier);
        if (tier != e.Tier || e.TierStale)
        {
            e.Tier = tier;
            e.TierStale = false;
            ApplyAttachmentTier(e);
        }
        if (!e.Grounded && (!e.HasTarget || e.Pos == e.Target)
            && e.Pos.DistanceSquaredTo(selfPos) <= FloorProbeRange * FloorProbeRange)
            RegroundEntity(e);
    }

    private static void ApplyAttachmentTier(Ent e)
    {
        bool full = e.Tier == AttachmentTier.Full;
        bool weapons = e.Tier != AttachmentTier.Bare;
        if (e.Skeleton != null && GodotObject.IsInstanceValid(e.Skeleton))
            foreach (var child in e.Skeleton.GetChildren())
            {
                if (child is not BoneAttachment3D attach) continue;
                string name = attach.Name;
                if (name.StartsWith(WeaponNodePrefix, StringComparison.Ordinal) || name == ClanGauntletNode)
                {
                    SetAttachmentShown(attach, weapons);
                    ShowGlow(attach, full);
                }
                else if (name.StartsWith(WingNodePrefix, StringComparison.Ordinal)
                         || name.StartsWith(HandFxNodePrefix, StringComparison.Ordinal)
                         || name.StartsWith(FxPlugNodePrefix, StringComparison.Ordinal))
                    SetAttachmentShown(attach, full);
            }
        FxSystem.SetCharacterDetail(e.Body, full);
    }

    private static void ShowGlow(Node attach, bool shown)
    {
        foreach (var child in attach.GetChildren())
        {
            if (child is FxInstance or FxWeaponGlow) SetAttachmentShown((Node3D)child, shown);
            else foreach (var glow in child.GetChildren())
                if (glow is FxInstance or FxWeaponGlow) SetAttachmentShown((Node3D)glow, shown);
        }
    }

    private static void SetAttachmentShown(Node3D node, bool shown)
    {
        node.Visible = shown;
        node.ProcessMode = shown ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
    }

    private void OnRotate(int id, float dir)
    {
        if (id == _myId) return;
        if (!_ents.TryGetValue(id, out var e)) return;
        FaceEntity(e, 180f - dir, immediate: false);
    }

    private void OnLookChange(int id, int lookSlot, int itemId, short durability)
    {
        if (id == _myId) return;
        if (!_ents.TryGetValue(id, out var e) || e.IsNpc) return;
        int gearIndex = GearIndexForLookSlot(lookSlot);
        if (gearIndex < 0) return;

        if (e.Gear.Length < InventoryConstants.VisualSlotCount)
            System.Array.Resize(ref e.Gear, InventoryConstants.VisualSlotCount);
        e.Gear[gearIndex] = itemId;

        QueueRedress(id, e);
    }

    private void QueueRedress(int id, Ent e)
    {
        _lookPaths.Clear();
        CollectLookPaths(_lookPaths, e.IsNpc, e.Race, e.Face, e.Hair, e.Gear, e.HelmetHidden,
                         e.NpcType, e.NpcId, clanGrade: 0);
        var paths = _lookPaths.ToArray();
        if (ScenesReady(paths))
        {
            _pendingRedress.Remove(id);
            RedressEntity(e);
        }
        else _pendingRedress[id] = paths;
    }

    private void ProcessPendingRedress()
    {
        if (_pendingRedress.Count == 0) return;
        _redressReady.Clear();
        foreach (var (id, paths) in _pendingRedress)
            if (!_ents.ContainsKey(id) || ScenesReady(paths)) _redressReady.Add(id);
        foreach (int id in _redressReady)
        {
            _pendingRedress.Remove(id);
            if (_ents.TryGetValue(id, out var e)) RedressEntity(e);
        }
    }

    private void RedressEntity(Ent e)
    {
        e.RigPaths = null;
        if (e.CrowdSlot >= 0)
        {
            ApplyCrowdLook(e);
            if (e.Rig == null) e.HitFxBox = ScaledBounds(e.CrowdModel!, e.Scale);
        }
        if (e.Anim == null || e.DefaultParts.Count == 0)
            return;
        RestorePartDefaults(e.Body, e.DefaultParts);
        GraftEquipment(e.Body, e.Race, e.Face, e.Gear, e.Hair, e.HelmetHidden);
        AttachWeapons(e.Body, e.Gear);
        e.WingAnims = AttachWings(e.Body, e.Gear, e.Race, _zone, scenes: SceneAt);
        e.WingsActive = true;
        System.Array.Clear(e.WingClips);
        AttachHandFx(e.Body, e.Gear, e.Race, _zone);
        RearmWornLook(e.Body, e.Gear);
        e.RenderDistance = -1f;
        RefreshEntityRenderCost(e);
        e.HitFxBox = null;
        e.TierStale = true;
    }

    private static int GearIndexForLookSlot(int lookSlot)
        => System.Array.IndexOf(InventoryConstants.VisualSlots, lookSlot);

    private void OnOut(int id)
    {
        _spawnQueue.Remove(id);
        bool redressPending = _pendingRedress.Remove(id);
        if (!_ents.Remove(id, out var e)) return;
        StateVisualForgetEntity(id);
        StealthForgetEntity(id);
        SkillFxForgetEntity(id);
        bool hasStall = _stalls.ContainsKey(id);
        ForgetStall(id);
        EndRemoteGather(id);
        if (hasStall || redressPending || e.RigAnim != null || e.Transformed)
        {
            DisposeEntity(e);
            return;
        }
        e.Parked = true;
        if (_crowd != null && e.CrowdSlot >= 0) CrowdPacking.Hide(_crowd.Entities, e.CrowdSlot);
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
        ReleaseCrowd(e);
        _anchors.Bodies.Remove(e.Body);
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

        var pos = GroundFor(info.X, info.Z, info.Y, e.Lift, out e.Grounded);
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
        e.TargetYaw = info.IsNpc ? SpawnYaw(info) : 180f - info.Dir;
        SetEntityYaw(e, e.TargetYaw);
        if (e.NameTag != null) e.NameTag.Modulate = NameColor(info);
        e.Plate?.Refresh();
        e.Plate?.SetClan(info.ClanName);
        e.Plate?.SetTitle(TitleTextOf(info.TitleId));
        if (!info.IsNpc)
        {
            if (info.Sitting) _sittingIds.Add(info.Id);
            e.Sitting = _sittingIds.Contains(info.Id);
            e.CombatStance = _stanceIds.Contains(info.Id);
            e.Gathering = info.Gathering;
            e.GatherFishing = info.GatherFishing;
            if (e.CapeId != info.CapeId || e.CapeR != info.CapeR || e.CapeG != info.CapeG || e.CapeB != info.CapeB)
            {
                e.CapeId = info.CapeId; e.CapeR = info.CapeR; e.CapeG = info.CapeG; e.CapeB = info.CapeB;
                DressEntityCape(e.Body, info);
            }
        }

        if (e.Dead)
        {
            e.Hp = e.MaxHp;
            UpdateEntHpBar(e);
        }
        e.Dead = false;
        e.CorpseRemoveAt = 0;
        e.ActionUntil = 0;
        e.ActionRank = 0;
        e.ActionClip = null;
        e.Clip = null;
        e.Flinch?.Stop();
        RefreshEntityCollision(e);
        ApplyGmFx(info.Id, Net.I.GmFxVisible(info.Id, info.IsGm));
        if (info.Invisible) StealthOnSpawn(info.Id);
        if (info.Dead) LayOutCorpse(e);
        else PlayClip(e, "idle", Now());
        if (e.Gathering && !info.Dead) BeginRemoteGather(info.Id, e.GatherFishing);
        RefreshNpcQuestMarker(e);
        AttachPendingStall(info.Id);
    }

    private static void RefreshBodyVisible(Ent e)
    {
        bool shown = !e.Parked && e.Alpha >= StealthCullAlpha;
        if (e.Body.Visible != shown) e.Body.Visible = shown;
    }

    private static void UpdateEntHpBar(Ent e)
    {
        if (e.Plate == null || e.MaxHp <= 0) return;
        if (e.IsNpc && !e.Attackable) return;
        e.Plate.SetHp(e.Hp / (float)e.MaxHp);
    }

    private void ApplyEntityTitle(Ent ent, int titleId)
    {
        ent.Plate?.SetTitle(TitleTextOf(titleId));
    }

    private static string TitleTextOf(int titleId) =>
        titleId != 0 && AchievementData.TitleOf(titleId) is { } title ? title.Name : "";

    private void OnEntityTitle(int charId, int titleId)
    {
        if (charId == _myId)
        {
            SelfPlate()?.SetTitle(TitleTextOf(titleId));
            RefreshTitleButton();
            if (_titleShown) RebuildTitleList();
            return;
        }

        if (_ents.TryGetValue(charId, out var ent))
            ApplyEntityTitle(ent, titleId);
    }

    private PlateStack? _selfPlate;

    private PlateStack? SelfPlate()
    {
        if (_selfPlate != null) return _selfPlate;
        if (_self == null) return null;

        if (!_selfNameTagFound)
        {
            _selfNameTagFound = true;
            _selfNameTag = FindFirst<Label3D>(_self);
        }

        if (_selfNameTag == null || !GodotObject.IsInstanceValid(_selfNameTag)) return null;
        return _selfPlate = new PlateStack(_selfNameTag);
    }

    private void ApplySelfClan(string clanName) => SelfPlate()?.SetClan(clanName);

    private Label3D? _selfNameTag;
    private bool _selfNameTagFound;

    private float HeadHeightOf(int charId)
    {
        if (charId != _myId)
            return _ents.TryGetValue(charId, out var e) && e.NameTag is { } tag
                ? Mathf.Max(0.4f, tag.Position.Y)
                : 1.7f;
        if (!_selfNameTagFound)
        {
            _selfNameTagFound = true;
            _selfNameTag = _self != null ? FindFirst<Label3D>(_self) : null;
        }
        return Mathf.Max(0.4f, _selfNameTag?.Position.Y ?? 1.9f);
    }

    private void OnEntityHp(int id, int hp, int maxHp, int damage)
    {
        if (!_ents.TryGetValue(id, out var e)) return;
        int old = e.MaxHp > 0 ? e.Hp : hp;
        e.Hp = hp; e.MaxHp = maxHp;
        UpdateEntHpBar(e);
        if (e.IsNpc || e.Attackable) { _lastHitId = id; _lastHitAt = Now(); }
        int shown = damage != 0 ? Mathf.Abs(damage) : Mathf.Max(0, old - hp);
        if (shown > 0)
        {
            CombatLogAdd($"You hit {e.Name} for {shown:n0} damage.", CombatLogKind.Damage);
            Floaters?.Damage(id, shown);
            if (hp > 0 && !e.Dead)
            {
                AudioStruck(id);
            }
        }
        else if (hp - old > 0 && old > 0)
        {
            CombatLogAdd($"{e.Name} recovered {hp - old:n0} HP.", CombatLogKind.Recovery);
            Floaters?.Cure(id, hp - old);
        }
    }

    private const float DefaultFootprint = 0.9f, DefaultBound = 1.0f;
    private const float FootprintMin = 0.45f, FootprintMax = 6f;
    private const float BoundMin = 0.7f, BoundMax = 10f;

    private static Aabb? BodyBounds(Node3D body)
    {
        Aabb? merged = null;

        void Walk(Node n)
        {
            if (n is Cape or BoneAttachment3D) return;
            if (n is MeshInstance3D { Mesh: not null } mi)
            {
                var a = mi.GlobalTransform * mi.GetAabb();
                if (a.Size != Vector3.Zero)
                    merged = merged.HasValue ? merged.Value.Merge(a) : a;
            }
            foreach (var child in n.GetChildren()) Walk(child);
        }

        Walk(body);
        return merged;
    }

    private static (float Footprint, float Bound) RadiiOf(Aabb? bounds)
    {
        if (bounds is not { } box) return (DefaultFootprint, DefaultBound);
        var s = box.Size;
        return (Mathf.Clamp(Mathf.Max(s.X, s.Z) * 0.5f, FootprintMin, FootprintMax),
                Mathf.Clamp(s.Length() * 0.5f, BoundMin, BoundMax));
    }

    private Color PlayerNameColor(int nation) =>
        nation == Net.I.Nation ? NamePlate.Ally : NamePlate.Enemy;

    private Color NameColor(EntitySnapshot info)
    {
        if (!info.IsNpc) return PlayerNameColor(info.Nation);
        if (!info.Attackable) return new Color(0.55f, 0.85f, 1f);
        int d = info.Level - Sheet.Level;
        if (d >= 4) return new Color(1f, 0.35f, 0.30f);
        if (d >= 0) return new Color(1f, 0.85f, 0.35f);
        return new Color(0.5f, 1f, 0.5f);
    }
}
