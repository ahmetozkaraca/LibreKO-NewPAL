using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class WorldEventFanout(SessionManager sessionManager, InterestPolicy policy)
{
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
        Fan(caster, null, record, includeSubject: true, casting: false, changesState: false,
            AreaLegacy(caster.CharacterId, skillId, targets, data));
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

        var now = policy.Now;
        var concealed = subject.IsInvisible;
        foreach (var viewer in sessionManager.Regions.GetNearbyUsers(subject))
        {
            if (concealed && !StealthSight.Detects(viewer, subject))
                continue;

            var tier = ReferenceEquals(viewer, other) ? EventTier.Self : ReachOf(viewer, subject, other, now);
            if (tier is not { } reached || (droppable && reached >= EventTier.Near && policy.Congested(viewer)))
                continue;

            _ = viewer.Client.SendPacket(packet);
        }
    }

    public void Flush()
    {
        if (!policy.BatchesEffects)
            return;

        var now = policy.Now;
        Parallel.ForEach(sessionManager.Snapshot(), viewer =>
        {
            var budget = new EffectBudget(now, policy.TimestampFrequency, policy.EffectBytesPerSecond, policy.Congested(viewer));
            viewer.Interest.Effects.Flush(budget, packet => _ = viewer.Client.SendPacket(packet));
        });
    }

    private void Fan(
        UserSession subject,
        UserSession? other,
        in EffectRecord record,
        bool includeSubject,
        bool casting,
        bool changesState,
        IReadOnlyList<Packet>? legacy = null)
    {
        Packet? single = null;
        if (includeSubject)
            SendLegacy(subject, record, legacy, ref single);

        var now = policy.Now;
        var caps = policy.CapsPlayers;
        var batches = caps && policy.BatchesEffects;
        var concealed = subject.IsInvisible;
        foreach (var viewer in sessionManager.Regions.GetNearbyUsers(subject))
        {
            if (concealed && !StealthSight.Detects(viewer, subject))
                continue;

            var tier = ReferenceEquals(viewer, other) ? EventTier.Self
                : Targets(record, viewer) ? EventTier.Party
                : ReachOf(viewer, subject, other, now);
            if (tier is not { } reached)
                continue;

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

            SendLegacy(viewer, record, legacy, ref single);
        }
    }

    private EventTier? ReachOf(UserSession viewer, UserSession subject, UserSession? other, long now)
    {
        if (!policy.CapsPlayers)
            return EventTier.Near;

        if (viewer.Interest.Visible.Contains(subject.CharacterId))
            return policy.TierOf(viewer, subject, now);

        if (other != null && viewer.Interest.Visible.Contains(other.CharacterId))
            return policy.TierOf(viewer, other, now);

        return PvpRules.SharesPartyWith(viewer, subject) ? EventTier.Party : null;
    }

    private static void SendLegacy(UserSession viewer, in EffectRecord record, IReadOnlyList<Packet>? legacy, ref Packet? single)
    {
        if (legacy != null)
        {
            foreach (var packet in legacy)
                _ = viewer.Client.SendPacket(packet);
            return;
        }

        _ = viewer.Client.SendPacket(single ??= EffectBatchPacketWriter.Legacy(record));
    }

    private static bool Targets(in EffectRecord record, UserSession viewer) =>
        record.Targets is { } targets && Array.IndexOf(targets, viewer.CharacterId) >= 0;

    private static List<Packet> AreaLegacy(int casterId, int skillId, int[] targets, ReadOnlySpan<int> data)
    {
        var packets = new List<Packet>(targets.Length + 1);
        foreach (var targetId in targets)
            packets.Add(MagicProcessPacketWriter.Create(MagicProcessOpcode.Effecting, skillId, casterId, targetId, data));
        packets.Add(MagicProcessPacketWriter.Create(
            MagicProcessOpcode.Effecting, skillId, casterId, MagicTargetingService.AreaTargetId, data));
        return packets;
    }
}
