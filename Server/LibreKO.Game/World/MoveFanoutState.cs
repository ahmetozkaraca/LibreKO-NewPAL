namespace LibreKO.Game.World;

public enum MoveClaim : byte
{
    Current,
    Due,
    NotDue,
}

public sealed class MoveFanoutState<TMove> where TMove : struct
{
    private const long DueSlackDivisor = 5;

    private readonly Lock _sync = new();
    private readonly Dictionary<int, Delivery> _deliveries = [];
    private long _version;
    private long _pruneAt;
    private volatile bool _deferred;

    public TMove Latest { get; private set; }

    public bool Deferred => _deferred;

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

        if (interval > InterestPolicy.EveryUpdate && now < delivery.DueAt - interval / DueSlackDivisor)
            return MoveClaim.NotDue;

        var nextDue = now - delivery.DueAt < interval ? delivery.DueAt + interval : now + interval;
        _deliveries[viewerId] = new Delivery(_version, nextDue);
        return MoveClaim.Due;
    }

    public void Conclude(bool deferred, long now, long pruneAge)
    {
        _deferred = deferred;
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

    public void Settle()
    {
        using var scope = _sync.EnterScope();
        _deferred = false;
    }

    private readonly record struct Delivery(long Version, long DueAt);
}
