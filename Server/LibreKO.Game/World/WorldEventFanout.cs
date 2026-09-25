using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class WorldEventFanout(SessionManager sessionManager, InterestPolicy policy)
{
    [ThreadStatic]
    private static List<(UserSession Viewer, EventTier Tier)>? t_recipients;

    [ThreadStatic]
    private static List<UserSession>? t_observers;

    [ThreadStatic]
    private static HashSet<int>? t_seen;

    public void Magic(
        UserSession subject,
        MagicProcessOpcode sub,
        int skillId,
        int casterId,
        int targetId,
        ReadOnlySpan<int> data = default,
        bool includeSubject = true,
        bool changesState = false)
    {
        var record = EffectRecord.Magic(sub, skillId, casterId, targetId, data);
        var other = targetId == subject.CharacterId ? null : sessionManager.GetByCharacterId(targetId);
        Fan(subject, other, record, includeSubject, sub == MagicProcessOpcode.Casting, changesState);
    }

    public void AreaMagic(UserSession caster, int skillId, IReadOnlyCollection<int> targetIds, ReadOnlySpan<int> data)
    {
        int[] targets = [.. targetIds];
        var record = EffectRecord.AreaMagic(skillId, caster.CharacterId, targets, data);
        Fan(caster, null, record, includeSubject: true, casting: false, changesState: false);
    }

    public void Attack(UserSession attacker, AttackResult result, int targetId)
    {
        var record = EffectRecord.Attack(result, attacker.CharacterId, targetId);
        Fan(attacker, sessionManager.GetByCharacterId(targetId), record, includeSubject: true, casting: false, changesState: false);
    }

    public void Share(UserSession subject, Packet packet, bool includeSubject = true, bool droppable = false, UserSession? other = null)
    {
        if (includeSubject)
            _ = subject.Client.SendPacket(packet);

        var recipients = Gather(subject, other, targets: null);
        foreach (var (viewer, tier) in recipients)
        {
            if (droppable && tier >= EventTier.Near && policy.Congested(viewer))
                continue;

            _ = viewer.Client.SendPacket(packet);
        }

        recipients.Clear();
    }

    public void Flush()
    {
        if (!policy.BatchesEffects)
            return;

        var now = policy.Now;
        Parallel.ForEach(sessionManager.Snapshot(), viewer =>
            viewer.Interest.Effects.Flush(
                new EffectBudget(now, policy.TimestampFrequency, policy.EffectBytesPerSecond, policy.Congested(viewer)),
                viewer.Client));
    }

    private void Fan(
        UserSession subject,
        UserSession? other,
        in EffectRecord record,
        bool includeSubject,
        bool casting,
        bool changesState)
    {
        var legacy = new LegacyPackets();
        if (includeSubject)
            legacy.SendTo(subject, record);

        var caps = policy.TracksVisibility;
        var batches = caps && policy.BatchesEffects;
        var recipients = Gather(subject, other, record.Targets);
        foreach (var (viewer, tier) in recipients)
        {
            var reached = tier;
            if (casting && reached > EventTier.Party && !policy.WithinCastingDistance(viewer, subject))
                continue;

            if (changesState)
                reached = (EventTier)Math.Min((byte)reached, (byte)EventTier.Relation);

            var effects = viewer.Interest.Effects;
            if (batches && viewer.Interest.AcceptsEffectBatch && (reached >= EventTier.Party || effects.Holds(record)))
            {
                effects.Add(record, reached);
                continue;
            }

            if (caps && ((reached >= EventTier.Near && policy.Congested(viewer) && !effects.Closes(record))
                || !effects.AdmitImmediate(record)))
                continue;

            legacy.SendTo(viewer, record);
        }

        recipients.Clear();
    }

    private List<(UserSession Viewer, EventTier Tier)> Gather(UserSession subject, UserSession? other, int[]? targets)
    {
        var recipients = t_recipients ??= [];
        recipients.Clear();
        var seen = t_seen ??= [];
        seen.Clear();
        if (targets != null)
        {
            foreach (var targetId in targets)
                seen.Add(targetId);
        }

        if (!policy.TracksVisibility)
        {
            GatherRegion(subject, other, targets != null ? seen : null, recipients);
            return recipients;
        }

        seen.Clear();
        seen.Add(subject.CharacterId);
        if (other != null)
            Consider(subject, other, EventTier.Self, recipients, seen);

        if (targets != null)
        {
            foreach (var targetId in targets)
            {
                if (sessionManager.GetByCharacterId(targetId) is { } target)
                    Consider(subject, target, EventTier.Party, recipients, seen);
            }
        }

        GatherObservers(subject, subject, recipients, seen);
        if (other != null)
            GatherObservers(subject, other, recipients, seen);

        if (subject.IsInParty && sessionManager.Parties.GetParty(subject.PartyIndex) is { } party)
        {
            foreach (var memberId in party.MemberIds)
            {
                if (memberId != PartyGroup.NoMember && sessionManager.GetByCharacterId(memberId) is { } member)
                    Consider(subject, member, EventTier.Party, recipients, seen);
            }
        }

        return recipients;
    }

    private void GatherRegion(
        UserSession subject, UserSession? other, HashSet<int>? targets, List<(UserSession, EventTier)> recipients)
    {
        var concealed = subject.IsInvisible;
        foreach (var viewer in sessionManager.Regions.GetNearbyUsers(subject))
        {
            if (concealed && !StealthSight.Detects(viewer, subject))
                continue;

            var tier = ReferenceEquals(viewer, other) ? EventTier.Self
                : targets != null && targets.Contains(viewer.CharacterId) ? EventTier.Party
                : EventTier.Near;
            recipients.Add((viewer, tier));
        }
    }

    private void GatherObservers(
        UserSession subject, UserSession watched, List<(UserSession, EventTier)> recipients, HashSet<int> seen)
    {
        var observers = t_observers ??= [];
        watched.Interest.Observers.CopyTo(observers);
        var now = policy.Now;
        foreach (var viewer in observers)
        {
            if (Admits(subject, viewer, seen))
                recipients.Add((viewer, policy.TierOf(viewer, watched, now)));
        }

        observers.Clear();
    }

    private static void Consider(
        UserSession subject, UserSession viewer, EventTier tier, List<(UserSession, EventTier)> recipients, HashSet<int> seen)
    {
        if (Admits(subject, viewer, seen))
            recipients.Add((viewer, tier));
    }

    private static bool Admits(UserSession subject, UserSession viewer, HashSet<int> seen) =>
        seen.Add(viewer.CharacterId)
        && RegionManager.AreNear(subject, viewer)
        && (!subject.IsInvisible || StealthSight.Detects(viewer, subject));

    private struct LegacyPackets
    {
        private Packet? _single;
        private List<Packet>? _area;

        public void SendTo(UserSession viewer, in EffectRecord record)
        {
            if (record.Kind != EffectRecordKind.AreaMagic)
            {
                _ = viewer.Client.SendPacket(_single ??= EffectBatchPacketWriter.Legacy(record));
                return;
            }

            foreach (var packet in _area ??= EffectBatchPacketWriter.AreaLegacy(record))
                _ = viewer.Client.SendPacket(packet);
        }
    }
}
