using System.Collections.Concurrent;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class InterestState
{
    private readonly ConcurrentDictionary<int, long> _attackers = new();
    private TargetMark? _target;
    private PublishedMove? _published;

    public MoveFanoutState<MoveBatchPacketWriter.PlayerMove> Fanout { get; } = new();

    public InterestState() => Visible = new VisiblePlayers(Effects.Forget);

    public VisiblePlayers Visible { get; }

    public MoveOutbox Outbox { get; } = new();

    public bool AcceptsMoveBatch { get; set; }

    public bool AcceptsEffectBatch { get; set; }

    public int AnnouncedCap { get; set; }

    public EffectOutbox Effects { get; } = new();

    public PublishedMove? Published => Volatile.Read(ref _published);

    public void Publish(PublishedMove move) => Volatile.Write(ref _published, move);

    public void NoteTarget(int targetId, long now) => Volatile.Write(ref _target, new TargetMark(targetId, now));

    public bool Targets(int id, long since) =>
        Volatile.Read(ref _target) is { } mark && mark.Id == id && mark.At >= since;

    public void NoteAttacker(int attackerId, long now, long forgetBefore)
    {
        _attackers[attackerId] = now;
        foreach (var (id, at) in _attackers)
        {
            if (at < forgetBefore)
                _attackers.TryRemove(new KeyValuePair<int, long>(id, at));
        }
    }

    public bool AttackedBy(int id, long since) => _attackers.TryGetValue(id, out var at) && at >= since;

    private sealed record TargetMark(int Id, long At);
}
