namespace LibreKO.Game.World;

public enum MoveClaim : byte
{
    Current,
    Due,
    NotDue,
}

public sealed class MoveFanoutState<TMove> where TMove : struct
{
    private readonly Lock _sync = new();
    private readonly Dictionary<int, Delivery> _deliveries = [];
    private long _version;
    private long _pruneAt;

    public TMove Latest { get; private set; }

    public Lock.Scope Enter() => _sync.EnterScope();

    public void Publish(TMove move)
    {
        Latest = move;
        _version++;
    }

    public MoveClaim Claim(int viewerId, long interval, long now)
    {
        _deliveries.TryGetValue(viewerId, out var delivery);
        if (delivery.Version == _version)
            return MoveClaim.Current;

        var dueAt = delivery.DueAt;
        if (!InterestPolicy.TryClaim(ref dueAt, interval, now))
            return MoveClaim.NotDue;

        _deliveries[viewerId] = new Delivery(_version, dueAt);
        return MoveClaim.Due;
    }

    public void Prune(long now, long pruneAge)
    {
        if (now < _pruneAt)
            return;

        _pruneAt = now + pruneAge;
        var forgetBefore = now - pruneAge;
        foreach (var (viewerId, delivery) in _deliveries)
        {
            if (delivery.DueAt < forgetBefore)
                _deliveries.Remove(viewerId);
        }
    }

    private readonly record struct Delivery(long Version, long DueAt);
}
