using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.World;

public sealed class InterestState
{
    public const int RememberedAttackers = 8;

    private readonly Lock _attackerSync = new();
    private readonly int[] _attackerIds = new int[RememberedAttackers];
    private readonly long[] _attackedAt = new long[RememberedAttackers];
    private int _attackerCount;
    private TargetMark? _target;
    private PublishedMove? _published;
    private PublishedMove? _broadcast;
    private StampedPackets? _appearance;

    public InterestState(UserSession owner)
    {
        Visible = new VisiblePlayers(owner, Effects.Forget);
    }

    public VisiblePlayers Visible { get; }

    public ViewerSet Observers { get; } = new();

    public NpcMoveOutbox NpcOutbox { get; } = new();

    public bool AcceptsMoveBatch { get; set; }

    public bool AcceptsEffectBatch { get; set; }

    public int AnnouncedCap { get; set; }

    public EffectOutbox Effects { get; } = new();

    public PublishedMove? Published => Volatile.Read(ref _published);

    public void Publish(PublishedMove move) => Volatile.Write(ref _published, move);

    public void SettleMove()
    {
        if (Published is { Settled: false } published)
            Publish(published.AsSettled());
    }

    public PublishedMove? TakeUnbroadcast()
    {
        var published = Published;
        if (published == null || published.Settled || ReferenceEquals(published, Volatile.Read(ref _broadcast)))
            return null;

        Volatile.Write(ref _broadcast, published);
        return published;
    }

    public IReadOnlyList<Packet> AppearanceFor<TState>(long stamp, TState state, Func<TState, IReadOnlyList<Packet>> build)
    {
        if (Volatile.Read(ref _appearance) is { } cached && cached.Stamp == stamp)
            return cached.Packets;

        var packets = build(state);
        Volatile.Write(ref _appearance, new StampedPackets(stamp, packets));
        return packets;
    }

    public void NoteTarget(int targetId, long now) => Volatile.Write(ref _target, new TargetMark(targetId, now));

    public bool Targets(int id, long since) =>
        Volatile.Read(ref _target) is { } mark && mark.Id == id && mark.At >= since;

    public void NoteAttacker(int attackerId, long now)
    {
        using var scope = _attackerSync.EnterScope();
        var slot = Array.IndexOf(_attackerIds, attackerId, 0, _attackerCount);
        if (slot < 0)
        {
            if (_attackerCount < RememberedAttackers)
                slot = _attackerCount++;
            else
                slot = OldestAttacker();
        }

        _attackerIds[slot] = attackerId;
        _attackedAt[slot] = now;
    }

    public bool AttackedBy(int id, long since)
    {
        if (Volatile.Read(ref _attackerCount) == 0)
            return false;

        using var scope = _attackerSync.EnterScope();
        var slot = Array.IndexOf(_attackerIds, id, 0, _attackerCount);
        return slot >= 0 && _attackedAt[slot] >= since;
    }

    private int OldestAttacker()
    {
        var oldest = 0;
        for (var slot = 1; slot < RememberedAttackers; slot++)
        {
            if (_attackedAt[slot] < _attackedAt[oldest])
                oldest = slot;
        }

        return oldest;
    }

    private sealed record TargetMark(int Id, long At);

    private sealed record StampedPackets(long Stamp, IReadOnlyList<Packet> Packets);
}
