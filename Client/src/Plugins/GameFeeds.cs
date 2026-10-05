namespace LibreKO.Plugins;

internal enum GameFeed
{
    Character,
    Status,
    Clock,
    War,
    Party,
    Trade,
    Shop,
    Warehouse,
    Upgrade,
    Npc,
    QuestNotifications,
    Clans,
}

internal sealed class FeedQueue
{
    private readonly Action<Action> _defer;
    private readonly Action<GameFeed> _raise;
    private readonly List<GameFeed> _pending = new();

    public FeedQueue(Action<Action> defer, Action<GameFeed> raise)
    {
        _defer = defer;
        _raise = raise;
    }

    public void Queue(GameFeed feed)
    {
        if (_pending.Contains(feed)) return;
        _pending.Add(feed);
        if (_pending.Count == 1) _defer(Flush);
    }

    private void Flush()
    {
        var feeds = _pending.ToArray();
        _pending.Clear();
        foreach (var feed in feeds) _raise(feed);
    }
}
