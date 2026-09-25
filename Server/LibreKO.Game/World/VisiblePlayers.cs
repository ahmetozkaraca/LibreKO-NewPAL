using System.Collections.Concurrent;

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

    private readonly Lock _sync = new();
    private readonly Dictionary<int, int> _slots = [];
    private readonly ConcurrentDictionary<int, byte> _members = new();
    private readonly Func<int, bool> _shows;
    private readonly Action<int> _forgotten;
    private UserSession[] _users = new UserSession[InitialCapacity];
    private MoveDelivery[] _deliveries = new MoveDelivery[InitialCapacity];
    private int _count;
    private long _refreshAt = NeverReconciled;

    public VisiblePlayers(Action<int> forgotten)
    {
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

    public bool Contains(int characterId) => _members.ContainsKey(characterId);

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
        if (!_slots.ContainsKey(user.CharacterId))
        {
            if (!always && _count >= cap)
                return false;

            Append(user, default);
        }

        show();
        _members[user.CharacterId] = default;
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
        using var scope = _sync.EnterScope();
        var chosen = select(_shows);
        var kept = new Dictionary<int, MoveDelivery>(_count);
        for (var slot = 0; slot < _count; slot++)
            kept[_users[slot].CharacterId] = _deliveries[slot];

        List<UserSession> added = [];
        Clear();
        foreach (var user in chosen)
        {
            if (_slots.ContainsKey(user.CharacterId))
                continue;

            if (kept.Remove(user.CharacterId, out var delivery))
                Append(user, delivery);
            else
            {
                Append(user, default);
                added.Add(user);
            }
        }

        foreach (var removed in kept.Keys)
        {
            _members.TryRemove(removed, out _);
            _forgotten(removed);
        }

        Volatile.Write(ref _refreshAt, refreshAt);
        apply(new VisibleChange(chosen, added, [.. kept.Keys]));
        foreach (var user in added)
            _members[user.CharacterId] = default;
    }

    public void Visit<TState>(in TState state, MoveDeliveryVisitor<TState> visit)
    {
        using var scope = _sync.EnterScope();
        for (var slot = 0; slot < _count; slot++)
            visit(state, _users[slot], ref _deliveries[slot]);
    }

    private void BringRefreshForward(long now)
    {
        if (_refreshAt != NeverReconciled)
            Volatile.Write(ref _refreshAt, Math.Min(_refreshAt, now));
    }

    private void Append(UserSession user, MoveDelivery delivery)
    {
        if (_count == _users.Length)
        {
            Array.Resize(ref _users, _count * 2);
            Array.Resize(ref _deliveries, _count * 2);
        }

        _users[_count] = user;
        _deliveries[_count] = delivery;
        _slots[user.CharacterId] = _count;
        _count++;
    }

    private void Remove(int characterId)
    {
        if (!_slots.Remove(characterId, out var slot))
            return;

        _members.TryRemove(characterId, out _);
        _forgotten(characterId);
        var last = --_count;
        if (slot != last)
        {
            _users[slot] = _users[last];
            _deliveries[slot] = _deliveries[last];
            _slots[_users[slot].CharacterId] = slot;
        }

        _users[last] = null!;
        _deliveries[last] = default;
    }

    private void Clear()
    {
        Array.Clear(_users, 0, _count);
        Array.Clear(_deliveries, 0, _count);
        _slots.Clear();
        _count = 0;
    }
}
