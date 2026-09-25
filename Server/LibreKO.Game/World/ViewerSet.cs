namespace LibreKO.Game.World;

public sealed class ViewerSet
{
    private const int InitialCapacity = 16;

    private readonly Lock _sync = new();
    private readonly Dictionary<UserSession, int> _slots = new(ReferenceEqualityComparer.Instance);
    private UserSession[] _viewers = new UserSession[InitialCapacity];
    private int _count;

    public void Add(UserSession viewer)
    {
        using var scope = _sync.EnterScope();
        if (_slots.ContainsKey(viewer))
            return;

        if (_count == _viewers.Length)
            Array.Resize(ref _viewers, _count * 2);

        _viewers[_count] = viewer;
        _slots[viewer] = _count++;
    }

    public void Remove(UserSession viewer)
    {
        using var scope = _sync.EnterScope();
        if (!_slots.Remove(viewer, out var slot))
            return;

        var last = --_count;
        if (slot != last)
        {
            _viewers[slot] = _viewers[last];
            _slots[_viewers[slot]] = slot;
        }

        _viewers[last] = null!;
    }

    public void CopyTo(List<UserSession> into)
    {
        into.Clear();
        using var scope = _sync.EnterScope();
        into.AddRange(new ReadOnlySpan<UserSession>(_viewers, 0, _count));
    }
}
