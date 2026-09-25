using System.Buffers;
using LibreKO.Game.Configuration;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public enum EventTier : byte
{
    Self,
    Relation,
    Party,
    Near,
    Clan,
    Mid,
    Far,
}

public sealed class InterestPolicy(IOptions<GameServerSettings> settings, TimeProvider time)
{
    public const long EveryUpdate = 0;
    public const int Unlimited = int.MaxValue;
    private const long DueSlackDivisor = 5;
    private const float DeliveryMemorySeconds = 10f;
    private const float RefreshSpread = 0.5f;
    private const double GoldenFraction = 0.6180339887498949;

    [ThreadStatic]
    private static List<int>? t_chosen;

    [ThreadStatic]
    private static List<UserSession>? t_selected;

    private InterestSettings Interest => settings.Value.Interest;

    public bool TiersMovement => Interest.TieredMovement;

    public bool CapsPlayers => Interest.VisiblePlayerCap > InterestSettings.NoVisiblePlayerCap;

    public bool BatchesMovement => Interest.BatchMovement;

    public bool BatchesEffects => Interest.BatchEffects;

    public bool TracksVisibility => TiersMovement || CapsPlayers || BatchesMovement;

    public bool ShapesNpcMoves => TiersMovement || BatchesMovement;

    public int EffectBytesPerSecond => Interest.EffectBytesPerSecond;

    public long Now => time.GetTimestamp();

    public long TimestampFrequency => time.TimestampFrequency;

    public long DeliveryMemory => Ticks(DeliveryMemorySeconds);

    public int CapFor(UserSession viewer)
    {
        var announced = viewer.Interest.AnnouncedCap;
        var limit = Interest.AnnouncedCapLimit;
        if (announced > InterestSettings.NoVisiblePlayerCap && limit > InterestSettings.NoVisiblePlayerCap)
            return Math.Min(announced, limit);

        return CapsPlayers ? Interest.VisiblePlayerCap : Unlimited;
    }

    public bool Congested(UserSession viewer)
    {
        var limit = Interest.DroppableQueueLimit;
        return limit > InterestSettings.NeverDrop && viewer.Client.QueuedPackets >= limit;
    }

    public long NextCapRefresh(UserSession viewer, long now)
    {
        var spread = 1f + RefreshSpread * (float)(viewer.CharacterId * GoldenFraction % 1.0);
        return now + Ticks(Interest.CapRefreshSeconds * spread);
    }

    public long IntervalFor(float distanceSquared, bool fullRate) =>
        fullRate ? EveryUpdate : MoveTiersAt(Now).IntervalFor(distanceSquared);

    public MoveTiers MoveTiersAt(long now)
    {
        var interest = Interest;
        return new MoveTiers(
            interest.TieredMovement,
            interest.NearDistance * interest.NearDistance,
            interest.MidDistance * interest.MidDistance,
            interest.NearRateHz > InterestSettings.EveryUpdateRate ? Ticks(1f / interest.NearRateHz) : EveryUpdate,
            Ticks(1f / interest.MidRateHz),
            Ticks(1f / interest.FarRateHz),
            RelationSince(now));
    }

    public static bool TryClaim(ref long dueAt, long interval, long now)
    {
        if (interval > EveryUpdate && now < dueAt - interval / DueSlackDivisor)
            return false;

        dueAt = now - dueAt < interval ? dueAt + interval : now + interval;
        return true;
    }

    public bool IsFullRate(UserSession viewer, UserSession mover, long now) => IsRelated(viewer, mover, RelationSince(now));

    internal static bool IsRelated(UserSession viewer, UserSession mover, long since) =>
        PvpRules.SharesPartyWith(viewer, mover)
        || viewer.Interest.Targets(mover.CharacterId, since)
        || mover.Interest.Targets(viewer.CharacterId, since)
        || viewer.Interest.AttackedBy(mover.CharacterId, since);

    public bool IsFullRate(UserSession viewer, NpcInstance mover, long now)
        => mover.TargetUserId == viewer.CharacterId
            || viewer.Interest.Targets(mover.UniqueId, RelationSince(now));

    public bool AlwaysShows(UserSession viewer, UserSession user, long now) => IsFullRate(viewer, user, now);

    public EventTier TierOf(UserSession viewer, UserSession subject, long now)
    {
        var since = RelationSince(now);
        if (viewer.Interest.Targets(subject.CharacterId, since)
            || subject.Interest.Targets(viewer.CharacterId, since)
            || viewer.Interest.AttackedBy(subject.CharacterId, since))
            return EventTier.Relation;

        if (PvpRules.SharesPartyWith(viewer, subject))
            return EventTier.Party;

        var interest = Interest;
        var distanceSquared = Reach.DistanceSquared(viewer.X, viewer.Z, subject.X, subject.Z);
        if (distanceSquared <= interest.NearDistance * interest.NearDistance)
            return EventTier.Near;
        if (ClanRules.SharesClan(viewer, subject))
            return EventTier.Clan;
        return distanceSquared <= interest.MidDistance * interest.MidDistance ? EventTier.Mid : EventTier.Far;
    }

    public bool WithinCastingDistance(UserSession viewer, UserSession caster)
    {
        var reach = Interest.CastingDistance;
        return reach <= 0f || Reach.DistanceSquared(viewer.X, viewer.Z, caster.X, caster.Z) <= reach * reach;
    }

    public IReadOnlyList<UserSession> SelectVisible(
        UserSession viewer, IReadOnlyList<UserSession> candidates, Func<int, bool> shown)
    {
        var now = Now;
        var pool = ArrayPool<VisibleCandidate>.Shared.Rent(candidates.Count);
        try
        {
            for (var index = 0; index < candidates.Count; index++)
            {
                var user = candidates[index];
                pool[index] = new VisibleCandidate(
                    user.CharacterId,
                    Reach.DistanceSquared(viewer.X, viewer.Z, user.X, user.Z),
                    AlwaysShows(viewer, user, now),
                    ClanRules.SharesClan(viewer, user));
            }

            var chosen = t_chosen ??= [];
            VisibleSetSelector.Select(
                pool.AsSpan(0, candidates.Count), shown, CapFor(viewer), Interest.CapHysteresis, Interest.ClanRankBoost, chosen);

            var selected = t_selected ??= [];
            selected.Clear();
            foreach (var index in chosen)
                selected.Add(candidates[index]);
            return selected;
        }
        finally
        {
            ArrayPool<VisibleCandidate>.Shared.Return(pool);
        }
    }

    public void NoteTarget(UserSession session, int targetId) => session.Interest.NoteTarget(targetId, Now);

    public void NoteAttack(UserSession attacker, UserSession victim)
    {
        var now = Now;
        victim.Interest.NoteAttacker(attacker.CharacterId, now, RelationSince(now));
        if (TracksVisibility)
            victim.Interest.Visible.RefreshUnlessShown(attacker.CharacterId, now);
    }

    public long Ticks(float seconds) => (long)(seconds * time.TimestampFrequency);

    private long RelationSince(long now) => now - Ticks(Interest.RelationMemorySeconds);
}

public readonly struct MoveTiers(
    bool tiers, float nearSquared, float midSquared, long near, long mid, long far, long relationSince)
{
    public long IntervalFor(float distanceSquared) =>
        distanceSquared <= nearSquared ? near
        : distanceSquared <= midSquared ? mid
        : far;

    public bool Claim(ref long dueAt, UserSession viewer, UserSession mover, bool stops, long now)
    {
        if (stops || !tiers)
            return InterestPolicy.TryClaim(ref dueAt, InterestPolicy.EveryUpdate, now);

        var interval = IntervalFor(Reach.DistanceSquared(viewer.X, viewer.Z, mover.X, mover.Z));
        return InterestPolicy.TryClaim(ref dueAt, interval, now)
            || (InterestPolicy.IsRelated(viewer, mover, relationSince)
                && InterestPolicy.TryClaim(ref dueAt, InterestPolicy.EveryUpdate, now));
    }
}
