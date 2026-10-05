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
    private const float MoveFacingEpsSq = 0.04f;
    private const float MoveFacingWarpSq = 900f;
    private const float MovePlaybackSeconds = 1.5f;
    private const float MovePlaybackDamp = 0.85f;
    private const float NpcMovePlaybackSeconds = 0.3f;
    private const float NpcMoveIntervalCap = 1.5f;
    private const float RelistGlideSeconds = 0.5f;
    private const float MinRelistSpeed = 1f;
    private const float MoveHintEpsilon = 0.01f;
    private const float MovingSpeed = 0.1f;
    private const float EntityTurnDegPerSec = 720f;
    private const float EntityTurnSnapDeg = 0.5f;
    private const float CorpseMinSeconds = 3.0f;
    private const string DeadClip = "dead";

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
        e.ActionUntil = now + Mathf.Max((float)len, CorpseMinSeconds);
        e.ActionRank = ActionRankDeath;
        e.ActionClip = DeadClip;
        if (!settled || len <= 0) return;
        if (e.Anim != null) e.Anim.Advance(len);
        else if (crowd != null) e.Motion.Skip(len);
    }

    private static void RaiseEntity(Ent e, bool restoreHp)
    {
        e.Dead = false;
        e.CorpseRemoveAt = 0;
        ClearEntityAction(e);
        if (restoreHp) e.Hp = e.MaxHp;
    }

    private static void ClearEntityAction(Ent e)
    {
        e.ActionUntil = 0;
        e.ActionRank = 0;
        e.ActionClip = null;
        e.Clip = null;
    }

    private static bool BlocksMovement(Ent e) =>
        !e.Dead && (e.IsNpc ? e.NpcType == NpcTypes.Scarecrow : e.Attackable);

    private void RefreshEntityCollision(Ent e)
    {
        RefreshGateBlocker(e);
        _blockersDue = true;
    }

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

    private static void FlushBody(Ent e, double now)
    {
        e.Body.Transform = EntityXform(e);
        e.FlushedPos = e.Pos;
        e.FlushedYaw = e.Yaw;
        e.FlushedAt = now;
        e.BodyStale = false;
    }

    private static bool BodyDrifted(Ent e) =>
        BodyFlush.Drifted(e.Pos.DistanceSquaredTo(e.FlushedPos), Mathf.Abs(e.Yaw - e.FlushedYaw));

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
            RaiseEntity(e, restoreHp: false);
            RefreshEntityCollision(e);
        }

        double now = Now();
        float interval = Mathf.Clamp((float)(now - e.LastMoveAt), NpcMovePlaybackSeconds, NpcMoveIntervalCap);
        e.LastMoveAt = now;

        var dest = GroundFor(x, z, y, e.Lift, out e.Grounded);
        float dxKo = x - e.KoX, dzKo = z - e.KoZ;
        float koMove2 = dxKo * dxKo + dzKo * dzKo;
        if (travelling && koMove2 > MoveFacingEpsSq)
            CancelEntityPosture(e, now);
        if (travelling && koMove2 > MoveFacingEpsSq && koMove2 < MoveFacingWarpSq)
        {
            bool backwards = velHint < 0f;
            FaceEntity(
                e,
                KoFacing - (backwards ? Coord.KoHeading(-dxKo, -dzKo) : Coord.KoHeading(dxKo, dzKo)),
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
        if (e.IsNpc && velHint > MoveHintEpsilon)
            playback = Mathf.Max(velHint, dist / interval);
        e.Speed = Mathf.Abs(velHint) > MoveHintEpsilon ? playback : 0f;
    }

    private static bool EntityMoving(Ent e) =>
        !e.Dead && e.HasTarget && e.Speed > MovingSpeed
        && e.Pos.DistanceTo(e.Target) > MoveArriveEps;

    private void OnRotate(int id, float dir)
    {
        if (id == _myId) return;
        if (!_ents.TryGetValue(id, out var e)) return;
        FaceEntity(e, KoFacing - dir, immediate: false);
    }
}
