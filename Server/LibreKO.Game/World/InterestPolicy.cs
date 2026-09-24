using LibreKO.Game.Configuration;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public sealed class InterestPolicy(IOptions<GameServerSettings> settings, TimeProvider time)
{
    public const long EveryUpdate = 0;
    private const float DeliveryMemorySeconds = 10f;

    private InterestSettings Interest => settings.Value.Interest;

    public bool TiersMovement => Interest.TieredMovement;

    public bool CapsPlayers => Interest.VisiblePlayerCap > InterestSettings.NoVisiblePlayerCap;

    public bool BatchesMovement => Interest.BatchMovement;

    public bool ShapesPlayerMoves => TiersMovement || CapsPlayers || BatchesMovement;

    public bool ShapesNpcMoves => TiersMovement || BatchesMovement;

    public int VisiblePlayerCap => Interest.VisiblePlayerCap;

    public long Now => time.GetTimestamp();

    public long DeliveryMemory => Ticks(DeliveryMemorySeconds);

    public long NextCapRefresh(long now) => now + Ticks(Interest.CapRefreshSeconds);

    public long IntervalFor(float distanceSquared, bool fullRate)
    {
        var interest = Interest;
        if (fullRate || distanceSquared <= interest.NearDistance * interest.NearDistance)
            return EveryUpdate;

        var rateHz = distanceSquared <= interest.MidDistance * interest.MidDistance
            ? interest.MidRateHz
            : interest.FarRateHz;
        return Ticks(1f / rateHz);
    }

    public bool IsFullRate(UserSession viewer, UserSession mover, long now)
    {
        var since = RelationSince(now);
        return PvpRules.SharesPartyWith(viewer, mover)
            || viewer.Interest.Targets(mover.CharacterId, since)
            || mover.Interest.Targets(viewer.CharacterId, since)
            || viewer.Interest.AttackedBy(mover.CharacterId, since);
    }

    public bool IsFullRate(UserSession viewer, NpcInstance mover, long now)
        => mover.TargetUserId == viewer.CharacterId
            || viewer.Interest.Targets(mover.UniqueId, RelationSince(now));

    public bool AlwaysShows(UserSession viewer, UserSession user, long now)
        => ClanRules.SharesClan(viewer, user) || IsFullRate(viewer, user, now);

    public HashSet<int> SelectVisible(UserSession viewer, IReadOnlyCollection<UserSession> candidates, IReadOnlySet<int> shown)
    {
        var now = Now;
        var ranked = candidates
            .Select(user => new VisibleCandidate(
                user.CharacterId,
                Reach.DistanceSquared(viewer.X, viewer.Z, user.X, user.Z),
                AlwaysShows(viewer, user, now)))
            .ToList();

        return VisibleSetSelector.Select(ranked, shown, VisiblePlayerCap, Interest.CapHysteresis);
    }

    public void NoteTarget(UserSession session, int targetId) => session.Interest.NoteTarget(targetId, Now);

    public void NoteAttack(UserSession attacker, UserSession victim)
    {
        var now = Now;
        victim.Interest.NoteAttacker(attacker.CharacterId, now, RelationSince(now));
        if (CapsPlayers)
            victim.Interest.Visible.RefreshUnlessShown(attacker.CharacterId, now);
    }

    private long RelationSince(long now) => now - Ticks(Interest.RelationMemorySeconds);

    private long Ticks(float seconds) => (long)(seconds * time.TimestampFrequency);
}
