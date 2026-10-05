using System;
using System.Runtime.CompilerServices;
using Godot;
using LibreKO.Crowd;

namespace LibreKO;

public partial class World
{
    private const float EntityRenderFade = 30f;

    private enum AttachmentKind
    {
        Other,
        Weapon,
        Gauntlet,
        Wing,
    }

    private static readonly ConditionalWeakTable<Node, StrongBox<AttachmentKind>> AttachmentKinds = new();

    private ulong _entityFrame;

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
        var cast = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        foreach (var mi in body.FindAll<MeshInstance3D>())
        {
            mi.CastShadow = cast;
            mi.VisibilityRangeEnd = CrowdSettings.CharacterDistance;
            mi.VisibilityRangeEndMargin = EntityRenderFade;
            mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
            SkinShare.FixBounds(mi);
        }
    }

    private static void MergeRigParts(Ent e)
    {
        if (Config.MergeCharacters && e.Anim != null) CharacterMerge.Apply(e.Body);
    }

    private void TickEntities(float dt, double now, Vector3 selfPos, Vector3 camPos, Vector3 camForward)
    {
        _entityFrame++;
        using (Perf.Measure(Perf.Section.CrowdTiers)) CrowdFrame(now, selfPos);
        float nameDist2 = CrowdSettings.NameplateDistance * CrowdSettings.NameplateDistance;
        float renderDist = CrowdSettings.CharacterDistance;
        var poses = _crowd != null ? _crowd.Entities : Span<float>.Empty;
        int players = 0, detailed = 0, crowd = 0;
        int animFull = 0, animThrottled = 0, animOff = 0, close = 0;
        float close2 = Perf.CloseEntityDist * Perf.CloseEntityDist;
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
                if (nodes) FlushNodeBody(e, now);
                else SyncCrowdBody(e, now);
            }
            if (e.Anim != null && !GodotObject.IsInstanceValid(e.Anim)) e.Anim = null;

            var toEntity = e.Pos - camPos;
            float camDist2 = toEntity.LengthSquared();
            if (camDist2 <= close2) close++;
            if (EntityLod.PassDue(e.LodSlot, _entityFrame)) UpdateEntityLod(e, Mathf.Sqrt(camDist2), selfPos);
            bool inView = EntityLod.InView(toEntity, camForward, e.BoundRadius);
            UpdateEntityAnimRate(e, camDist2, inView, renderDist);

            if (NeedsAnimEvents(e, now, selfPos)) AudioEntityStepTick(e, now);
            else e.StepClip = null;

            if (e.NameTag != null) UpdateEntityPlate(e, e.Pos.DistanceSquaredTo(selfPos) <= nameDist2);

            bool animates = e.Anim != null ? !e.AnimPaused : InCrowd(e);
            if (animates && !e.Dead && now >= e.ActionUntil)
            {
                if (e.ActionClip != null) { e.ActionClip = null; e.Clip = null; }
                PlayClip(e, LocomotionState(e), now);
            }
            if (e.CrowdSlot >= 0) WriteCrowdPose(e, now, poses, camDist2, renderDist, inView);
            if (e.WingAnims != null) TickEntityWings(e, now);
            if (e.Anim != null)
            {
                if (e.AnimPaused) animOff++;
                else if (e.Rate == AnimationRate.Full) animFull++;
                else animThrottled++;
            }
            if (e.Anim == null || e.AnimPaused || e.Rate == AnimationRate.Full) continue;
            e.AnimAccum += dt;
            if (e.Rate == AnimationRate.OffScreen || e.AnimAccum < EntityLod.ThrottledStep) continue;
            e.Anim.Advance(e.AnimAccum);
            AdvanceWings(e, e.AnimAccum);
            e.AnimAccum = 0;
        }
        using (Perf.Measure(Perf.Section.EntBlockers)) BlockerTick(now, selfPos);
        using (Perf.Measure(Perf.Section.CrowdSubmit)) SubmitCrowd(camPos);
        CrowdStats.NearbyPlayers = players;
        CrowdStats.DetailedCharacters = detailed;
        CrowdStats.CrowdCharacters = crowd;
        Perf.EntityTiers = (_ents.Count, animFull, animThrottled, crowd, animOff);
        Perf.CloseEntities = close;
    }

    private static string LocomotionState(Ent e) =>
        EntityMoving(e)
            ? e.Backwards ? WalkReverseState : e.Speed >= RunThreshold ? RunState : WalkState
            : e.Sitting ? SitState : IdleState;

    private static void FlushNodeBody(Ent e, double now)
    {
        if (BodyFlush.Due(e.Rate, BodyDrifted(e), now - e.FlushedAt)) FlushBody(e, now);
    }

    private static void UpdateEntityPlate(Ent e, bool near)
    {
        if (e.Plate == null) return;
        var filter = PlateFilter.Current;
        if (!PlateRules.ShowsName(PlateRules.KindOf(e.IsNpc, e.IsMonster, e.Attackable), near, filter)) return;
        e.Plate.Drive(e.Pos, e.Alpha >= StealthCullAlpha ? e.Alpha : 0f);
    }

    private static void UpdateEntityAnimRate(Ent e, float camDist2, bool inView, float renderDist)
    {
        if (e.Anim == null) return;
        var rate = Perf.SkipPoses ? AnimationRate.Paused : EntityLod.RateFor(camDist2, inView, renderDist, e.Rate);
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
            foreach (var child in e.Skeleton.Kids())
            {
                if (child is not BoneAttachment3D attach) continue;
                switch (AttachmentKindOf(attach))
                {
                    case AttachmentKind.Weapon or AttachmentKind.Gauntlet:
                        SetAttachmentShown(attach, weapons);
                        ShowGlow(attach, full);
                        break;
                    case AttachmentKind.Wing:
                        SetAttachmentShown(attach, full);
                        break;
                }
            }
        FxSystem.SetCharacterDetail(e.Body, full);
    }

    private static AttachmentKind AttachmentKindOf(Node attach)
    {
        if (AttachmentKinds.TryGetValue(attach, out var known)) return known.Value;
        string name = attach.Name;
        var kind = name.StartsWith(WeaponNodePrefix, StringComparison.Ordinal) ? AttachmentKind.Weapon
            : name == ClanGauntletNode ? AttachmentKind.Gauntlet
            : name.StartsWith(WingNodePrefix, StringComparison.Ordinal) ? AttachmentKind.Wing
            : AttachmentKind.Other;
        AttachmentKinds.AddOrUpdate(attach, new StrongBox<AttachmentKind>(kind));
        return kind;
    }

    private static void MarkAttachment(Node attach, AttachmentKind kind) =>
        AttachmentKinds.AddOrUpdate(attach, new StrongBox<AttachmentKind>(kind));

    private static void ShowGlow(Node attach, bool shown)
    {
        foreach (var child in attach.Kids())
        {
            if (child is FxInstance or FxWeaponGlow) SetAttachmentShown((Node3D)child, shown);
            else foreach (var glow in child.Kids())
                if (glow is FxInstance or FxWeaponGlow) SetAttachmentShown((Node3D)glow, shown);
        }
    }

    private static void SetAttachmentShown(Node3D node, bool shown)
    {
        node.Visible = shown;
        node.ProcessMode = shown ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
    }
}
