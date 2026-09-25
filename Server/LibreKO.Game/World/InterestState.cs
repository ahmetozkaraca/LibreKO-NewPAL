using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class InterestState
{
    private const int InitialAttackers = 8;
    private const int NoSlot = -1;

    private readonly Lock _attackerSync = new();
    private int[] _attackerIds = new int[InitialAttackers];
    private long[] _attackedAt = new long[InitialAttackers];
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

    public void SettleMove(MoveBatchPacketWriter.PlayerMove? fallback = null)
    {
        while (true)
        {
            var published = Published;
            var settled = published?.AsSettled()
                ?? (fallback is { } move ? new PublishedMove(move, settled: true) : null);
            if (settled == null || ReferenceEquals(settled, published)
                || ReferenceEquals(Interlocked.CompareExchange(ref _published, settled, published), published))
                return;
        }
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

    public void NoteAttacker(int attackerId, long now, long forgetBefore)
    {
        using var scope = _attackerSync.EnterScope();
        var slot = Array.IndexOf(_attackerIds, attackerId, 0, _attackerCount);
        if (slot == NoSlot)
            slot = ForgottenAttacker(forgetBefore);
        if (slot == NoSlot)
        {
            if (_attackerCount == _attackerIds.Length)
            {
                Array.Resize(ref _attackerIds, _attackerCount * 2);
                Array.Resize(ref _attackedAt, _attackerCount * 2);
            }

            slot = _attackerCount;
            Volatile.Write(ref _attackerCount, _attackerCount + 1);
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

    private int ForgottenAttacker(long forgetBefore)
    {
        for (var slot = 0; slot < _attackerCount; slot++)
        {
            if (_attackedAt[slot] < forgetBefore)
                return slot;
        }

        return NoSlot;
    }

    private sealed record TargetMark(int Id, long At);

    private sealed record StampedPackets(long Stamp, IReadOnlyList<Packet> Packets);
}
