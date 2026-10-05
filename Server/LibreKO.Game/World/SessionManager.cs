using System.Collections.Concurrent;
using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.World;

public class SessionManager
{
    private readonly ConcurrentDictionary<int, UserSession> _sessionsByCharacterId = new();
    private readonly ConcurrentDictionary<Guid, UserSession> _sessionsByClientId = new();
    private readonly Lock _snapshotSync = new();
    private readonly TimeProvider _time;
    private UserSession[] _snapshot = [];

    public SessionManager() : this(TimeProvider.System)
    {
    }

    public SessionManager(TimeProvider time)
    {
        _time = time;
        Regions = new RegionManager(time);
    }

    public TimeProvider Clock => _time;
    public RegionManager Regions { get; }
    public PartyManager Parties { get; } = new();
    public KnightsManager Knights { get; } = new();
    public BattleZoneManager Battle { get; } = new();
    public MapManager? Maps { get; set; }

    public UserSession? GetByCharacterId(int characterId)
    {
        _sessionsByCharacterId.TryGetValue(characterId, out var session);
        return session;
    }

    public UserSession? GetByClientId(Guid clientId)
    {
        _sessionsByClientId.TryGetValue(clientId, out var session);
        return session;
    }

    public UserSession CreateSession(IClient client, int characterId, int accountId)
    {
        var session = new UserSession(client, characterId, accountId) { Clock = _time };
        _sessionsByCharacterId[characterId] = session;
        _sessionsByClientId[client.Id] = session;
        RebuildSnapshot();
        return session;
    }

    public void RegisterSession(UserSession session)
    {
        _sessionsByCharacterId[session.CharacterId] = session;
        _sessionsByClientId[session.Client.Id] = session;
        RebuildSnapshot();
    }

    public void RemoveSession(UserSession session)
    {
        session.GenieTime.Pause();
        Regions.RemoveFromRegion(session);
        session.Interest.Visible.Release();
        _sessionsByCharacterId.TryRemove(new KeyValuePair<int, UserSession>(session.CharacterId, session));
        _sessionsByClientId.TryRemove(new KeyValuePair<Guid, UserSession>(session.Client.Id, session));
        RebuildSnapshot();
    }

    public UserSession? GetByName(string name)
    {
        foreach (var session in _sessionsByCharacterId.Values)
            if (string.Equals(session.Name, name, StringComparison.OrdinalIgnoreCase))
                return session;
        return null;
    }

    public int OnlineCount => _sessionsByCharacterId.Count;

    public IEnumerable<UserSession> GetAll() => Volatile.Read(ref _snapshot);

    public IReadOnlyList<UserSession> Snapshot() => Volatile.Read(ref _snapshot);

    public NpcInstance[] GetActiveAiNpcsSnapshot()
    {
        var activeNpcs = new List<NpcInstance>();
        var seenNpcIds = new HashSet<int>();

        foreach (var npc in Regions.GetNpcsNearPlayers())
            AddActive(npc, activeNpcs, seenNpcIds);

        foreach (var npc in Regions.GetEngagedNpcs())
            AddActive(npc, activeNpcs, seenNpcIds);

        return [.. activeNpcs];
    }

    public Task BroadcastToAll(Packet pkt)
    {
        foreach (var session in Volatile.Read(ref _snapshot))
            _ = session.Client.SendPacket(pkt);
        return Task.CompletedTask;
    }

    private static void AddActive(NpcInstance npc, List<NpcInstance> activeNpcs, HashSet<int> seenNpcIds)
    {
        if (npc.IsAlive && npc.HasAi && NpcWorldFilter.ShouldSpawnNormally(npc) && seenNpcIds.Add(npc.UniqueId))
            activeNpcs.Add(npc);
    }

    private void RebuildSnapshot()
    {
        using var scope = _snapshotSync.EnterScope();
        Volatile.Write(ref _snapshot, [.. _sessionsByCharacterId.Values]);
    }
}
