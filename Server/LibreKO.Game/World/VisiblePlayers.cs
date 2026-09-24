namespace LibreKO.Game.World;

public sealed record VisibleChange(IReadOnlySet<int> Previous, IReadOnlySet<int> Next)
{
    public IEnumerable<int> Added => Next.Where(id => !Previous.Contains(id));

    public IEnumerable<int> Removed => Previous.Where(id => !Next.Contains(id));
}

public sealed class VisiblePlayers
{
    private const long NeverReconciled = long.MaxValue;

    private readonly Lock _sync = new();
    private HashSet<int> _shown = [];
    private long _refreshAt = NeverReconciled;

    public bool RefreshDue(long now) => now >= Volatile.Read(ref _refreshAt);

    public bool Contains(int characterId)
    {
        using var scope = _sync.EnterScope();
        return _shown.Contains(characterId);
    }

    public void RefreshUnlessShown(int characterId, long now)
    {
        using var scope = _sync.EnterScope();
        if (_refreshAt != NeverReconciled && !_shown.Contains(characterId))
            Volatile.Write(ref _refreshAt, Math.Min(_refreshAt, now));
    }

    public bool Admit(int characterId, bool always, int cap, Action show)
    {
        using var scope = _sync.EnterScope();
        if (!_shown.Contains(characterId))
        {
            if (!always && _shown.Count >= cap)
                return false;

            _shown.Add(characterId);
        }

        show();
        return true;
    }

    public void Forget(int characterId, Action hide)
    {
        using var scope = _sync.EnterScope();
        _shown.Remove(characterId);
        hide();
    }

    public void Read(Action<IReadOnlySet<int>> reader)
    {
        using var scope = _sync.EnterScope();
        reader(_shown);
    }

    public void Reconcile(Func<IReadOnlySet<int>, HashSet<int>> select, long refreshAt, Action<VisibleChange> apply)
    {
        using var scope = _sync.EnterScope();
        var previous = _shown;
        _shown = select(previous);
        Volatile.Write(ref _refreshAt, refreshAt);
        apply(new VisibleChange(previous, _shown));
    }
}
