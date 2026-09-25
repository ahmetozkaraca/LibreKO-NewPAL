namespace LibreKO.Game.World;

public sealed record VisibleChange(
    IReadOnlyList<UserSession> Shown,
    IReadOnlyList<UserSession> Added,
    IReadOnlyList<int> Removed);

public struct MoveDelivery
{
    public PublishedMove? Sent;
    public long DueAt;
}

public delegate void MoveDeliveryVisitor<TState>(in TState state, UserSession user, ref MoveDelivery delivery);

public sealed class VisiblePlayers
{
    private const long NeverReconciled = long.MaxValue;
    private const int InitialCapacity = 16;

    [ThreadStatic]
    private static HashSet<int>? t_shown;

    [ThreadStatic]
    private static Dictionary<int, UserSession>? t_chosen;

    [ThreadStatic]
    private static List<UserSession>? t_added;

    [ThreadStatic]
    private static List<int>? t_removed;

    private readonly Lock _sync = new();
    private readonly Dictionary<int, int> _slots = [];
    private readonly UserSession _owner;
    private readonly Func<int, bool> _shows;
    private readonly Action<int> _forgotten;
    private UserSession[] _users = new UserSession[InitialCapacity];
    private MoveDelivery[] _deliveries = new MoveDelivery[InitialCapacity];
    private bool[] _announced = new bool[InitialCapacity];
    private int _count;
    private long _refreshAt = NeverReconciled;
    private bool _released;

    public VisiblePlayers(UserSession owner, Action<int> forgotten)
    {
        _owner = owner;
        _shows = _slots.ContainsKey;
        _forgotten = forgotten;
    }

    public bool RefreshDue(long now) => now >= Volatile.Read(ref _refreshAt);

    public int Count
    {
        get
        {
            using var scope = _sync.EnterScope();
            return _count;
        }
    }

    public bool Contains(int characterId)
    {
        using var scope = _sync.EnterScope();
        return _slots.TryGetValue(characterId, out var slot) && _announced[slot];
    }

    public void RefreshUnlessShown(int characterId, long now)
    {
        using var scope = _sync.EnterScope();
        if (!_slots.ContainsKey(characterId))
            BringRefreshForward(now);
    }

    public void RefreshBy(long now)
    {
        using var scope = _sync.EnterScope();
        BringRefreshForward(now);
    }

    public bool Admit(UserSession user, bool always, int cap, Action show)
    {
        using var scope = _sync.EnterScope();
        if (_released)
            return false;

        if (!_slots.TryGetValue(user.CharacterId, out var slot))
        {
            if (!always && _count >= cap)
                return false;

            slot = Append(user, default);
        }

        show();
        Announce(slot);
        return true;
    }

    public void Forget(int characterId, Action hide)
    {
        using var scope = _sync.EnterScope();
        Remove(characterId);
        hide();
    }

    public void Read(Action<Func<int, bool>> reader)
    {
        using var scope = _sync.EnterScope();
        reader(_shows);
    }

    public void Reconcile(
        Func<Func<int, bool>, IReadOnlyList<UserSession>> select,
        long refreshAt,
        Action<VisibleChange> apply)
    {
        var shown = t_shown ??= [];
        shown.Clear();
        using (_sync.EnterScope())
        {
            for (var slot = 0; slot < _count; slot++)
                shown.Add(_users[slot].CharacterId);
        }

        var chosen = select(shown.Contains);

        var byId = t_chosen ??= [];
        byId.Clear();
        foreach (var user in chosen)
            byId.TryAdd(user.CharacterId, user);

        using var scope = _sync.EnterScope();
        if (_released)
        {
            byId.Clear();
            return;
        }

        var removed = t_removed ??= [];
        removed.Clear();
        for (var slot = _count - 1; slot >= 0; slot--)
        {
            var user = _users[slot];
            if (byId.TryGetValue(user.CharacterId, out var kept) && ReferenceEquals(kept, user))
                continue;

            if (kept == null)
                removed.Add(user.CharacterId);
            Remove(user.CharacterId);
        }

        var added = t_added ??= [];
        added.Clear();
        foreach (var user in chosen)
        {
            if (_slots.ContainsKey(user.CharacterId))
                continue;

            Append(user, default);
            added.Add(user);
        }

        byId.Clear();
        Volatile.Write(ref _refreshAt, refreshAt);
        apply(new VisibleChange(chosen, added, removed));
        foreach (var user in added)
            Announce(_slots[user.CharacterId]);
        added.Clear();
        removed.Clear();
    }

    public void Release()
    {
        using var scope = _sync.EnterScope();
        for (var slot = 0; slot < _count; slot++)
        {
            _users[slot].Interest.Observers.Remove(_owner);
            _forgotten(_users[slot].CharacterId);
        }

        Clear();
        _released = true;
        Volatile.Write(ref _refreshAt, NeverReconciled);
    }

    public void Visit<TState>(in TState state, MoveDeliveryVisitor<TState> visit, Action<TState> finish)
    {
        using var scope = _sync.EnterScope();
        for (var slot = 0; slot < _count; slot++)
            visit(state, _users[slot], ref _deliveries[slot]);
        finish(state);
    }

    public void Barrier()
    {
        using var scope = _sync.EnterScope();
    }

    private void BringRefreshForward(long now)
    {
        if (_refreshAt != NeverReconciled)
            Volatile.Write(ref _refreshAt, Math.Min(_refreshAt, now));
    }

    private int Append(UserSession user, MoveDelivery delivery)
    {
        if (_count == _users.Length)
        {
            Array.Resize(ref _users, _count * 2);
            Array.Resize(ref _deliveries, _count * 2);
            Array.Resize(ref _announced, _count * 2);
        }

        var slot = _count++;
        _users[slot] = user;
        _deliveries[slot] = delivery;
        _announced[slot] = false;
        _slots[user.CharacterId] = slot;
        return slot;
    }

    private void Announce(int slot)
    {
        if (_announced[slot])
            return;

        _announced[slot] = true;
        _users[slot].Interest.Observers.Add(_owner);
    }

    private void Remove(int characterId)
    {
        if (!_slots.Remove(characterId, out var slot))
            return;

        _users[slot].Interest.Observers.Remove(_owner);
        _forgotten(characterId);
        var last = --_count;
        if (slot != last)
        {
            _users[slot] = _users[last];
            _deliveries[slot] = _deliveries[last];
            _announced[slot] = _announced[last];
            _slots[_users[slot].CharacterId] = slot;
        }

        _users[last] = null!;
        _deliveries[last] = default;
        _announced[last] = false;
    }

    private void Clear()
    {
        Array.Clear(_users, 0, _count);
        Array.Clear(_deliveries, 0, _count);
        Array.Clear(_announced, 0, _count);
        _slots.Clear();
        _count = 0;
    }
}
