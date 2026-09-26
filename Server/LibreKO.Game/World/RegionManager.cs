using System.Collections.Concurrent;
using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.World;

public class RegionManager(TimeProvider time)
{
    public const float RegionSize = 48.0f;
    public const int ViewDistance = 1;
    public const long NoRegionKey = -1;
    public const ushort OpenWorldRoom = 0;
    public const int FirstNpcId = 10000;

    private const int RoomShift = 40;
    private const int ZoneShift = 32;
    private const int RegionXShift = 16;
    private const int RegionMask = 0xFFFF;

    private readonly ConcurrentDictionary<long, ConcurrentDictionary<int, UserSession>> _regions = new();
    private readonly ConcurrentDictionary<int, NpcInstance> _npcs = new();
    private readonly ConcurrentDictionary<long, ConcurrentDictionary<int, NpcInstance>> _npcRegions = new();
    private readonly ConcurrentDictionary<int, NpcInstance> _engagedNpcs = new();
    private readonly ConcurrentDictionary<int, LootBundle> _bundles = new();
    private int _nextNpcId = FirstNpcId;
    private int _nextBundleId = 1;

    public RegionManager() : this(TimeProvider.System)
    {
    }

    private static long RegionKey(ushort room, byte zoneId, int rx, int rz) =>
        ((long)room << RoomShift) | ((long)zoneId << ZoneShift)
        | ((long)(rx & RegionMask) << RegionXShift) | (long)(rz & RegionMask);

    public static bool IsInWorld(UserSession session) => session.RegisteredRegionKey != NoRegionKey;

    public static bool AreNear(UserSession subject, UserSession viewer) =>
        IsInWorld(viewer)
        && viewer.Room == subject.Room
        && viewer.ZoneId == subject.ZoneId
        && Math.Abs(viewer.RegionX - subject.RegionX) <= ViewDistance
        && Math.Abs(viewer.RegionZ - subject.RegionZ) <= ViewDistance;

    public void AddToRegion(UserSession session) => session.WithLock(Register);

    public void RemoveFromRegion(UserSession session) => session.WithLock(Unregister);

    public bool UpdateRegion(UserSession session) => session.WithLock(this, static (s, regions) =>
    {
        if (s.RegionX == s.NewRegionX && s.RegionZ == s.NewRegionZ)
            return false;

        regions.Unregister(s);
        regions.Register(s);
        return true;
    });

    private void Register(UserSession session)
    {
        var key = RegionKey(session.Room, session.ZoneId, session.NewRegionX, session.NewRegionZ);
        var region = _regions.GetOrAdd(key, _ => new ConcurrentDictionary<int, UserSession>());
        region[session.CharacterId] = session;
        session.RegionX = session.NewRegionX;
        session.RegionZ = session.NewRegionZ;
        session.RegisteredRegionKey = key;
    }

    // Keyed by where the session was registered, never recomputed: a zone change moves both.
    private void Unregister(UserSession session)
    {
        var key = session.RegisteredRegionKey;
        if (key == NoRegionKey) return;
        if (_regions.TryGetValue(key, out var region))
            region.TryRemove(new KeyValuePair<int, UserSession>(session.CharacterId, session));
        session.RegisteredRegionKey = NoRegionKey;
    }

    public IEnumerable<UserSession> GetNearbyUsers(UserSession session)
        => GetNearbyUsersAt(session.Room, session.ZoneId, session.RegionX, session.RegionZ, session.CharacterId);

    public IEnumerable<UserSession> GetUsersAroundRegistration(UserSession session)
    {
        var key = session.RegisteredRegionKey;
        if (key == NoRegionKey)
            return [];

        return GetNearbyUsersAt(
            (ushort)(key >> RoomShift),
            (byte)(key >> ZoneShift),
            (short)(key >> RegionXShift),
            (short)key,
            session.CharacterId);
    }

    public IEnumerable<UserSession> GetNearbyUsersAt(ushort room, byte zoneId, int regionX, int regionZ, int excludeCharacterId)
    {
        for (var dx = -ViewDistance; dx <= ViewDistance; dx++)
        {
            for (var dz = -ViewDistance; dz <= ViewDistance; dz++)
            {
                var key = RegionKey(room, zoneId, regionX + dx, regionZ + dz);
                if (_regions.TryGetValue(key, out var region))
                {
                    foreach (var kvp in region)
                    {
                        if (kvp.Key != excludeCharacterId)
                            yield return kvp.Value;
                    }
                }
            }
        }
    }

    public Task SendToRegion(UserSession sender, Packet packet, bool excludeSender = true)
    {
        var concealed = sender.IsInvisible;
        foreach (var nearby in GetNearbyUsers(sender))
        {
            if (!concealed || StealthSight.Detects(nearby, sender))
                _ = nearby.Client.SendPacket(packet);
        }

        if (!excludeSender)
            _ = sender.Client.SendPacket(packet);

        return Task.CompletedTask;
    }

    public NpcInstance SpawnNpc(NpcInstance npc)
    {
        npc.UniqueId = Interlocked.Increment(ref _nextNpcId);
        _npcs[npc.UniqueId] = npc;
        AddNpcToRegion(npc);
        return npc;
    }

    private void AddNpcToRegion(NpcInstance npc)
    {
        var key = RegionKey(npc.Room, npc.ZoneId, npc.NewRegionX, npc.NewRegionZ);
        var region = _npcRegions.GetOrAdd(key, _ => new ConcurrentDictionary<int, NpcInstance>());
        region[npc.UniqueId] = npc;
        npc.RegionX = npc.NewRegionX;
        npc.RegionZ = npc.NewRegionZ;
    }

    public void RemoveNpc(NpcInstance npc)
    {
        if (!_npcs.TryRemove(new KeyValuePair<int, NpcInstance>(npc.UniqueId, npc)))
            return;

        _engagedNpcs.TryRemove(npc.UniqueId, out _);
        if (_npcRegions.TryGetValue(RegionKey(npc.Room, npc.ZoneId, npc.RegionX, npc.RegionZ), out var region))
            region.TryRemove(npc.UniqueId, out _);
    }

    public NpcInstance? GetNpc(int uniqueId)
    {
        _npcs.TryGetValue(uniqueId, out var npc);
        return npc;
    }

    public NpcInstance? GetNpcByProtoId(ushort room, byte zoneId, short npcId)
    {
        foreach (var npc in _npcs.Values)
        {
            if (npc.Room == room && npc.ZoneId == zoneId && npc.NpcId == npcId)
                return npc;
        }
        return null;
    }

    public IEnumerable<NpcInstance> GetNearbyNpcs(UserSession session)
        => GetNearbyNpcsAt(session.Room, session.ZoneId, session.RegionX, session.RegionZ);

    public IEnumerable<NpcInstance> GetNearbyNpcsAt(ushort room, byte zoneId, int regionX, int regionZ)
    {
        for (var dx = -ViewDistance; dx <= ViewDistance; dx++)
        {
            for (var dz = -ViewDistance; dz <= ViewDistance; dz++)
            {
                var key = RegionKey(room, zoneId, regionX + dx, regionZ + dz);
                if (_npcRegions.TryGetValue(key, out var region))
                {
                    foreach (var kvp in region)
                        yield return kvp.Value;
                }
            }
        }
    }

    public List<NpcInstance> GetNpcsNearPlayers()
    {
        var watched = new HashSet<long>();
        foreach (var (key, region) in _regions)
        {
            if (region.IsEmpty)
                continue;

            var room = (ushort)(key >> RoomShift);
            var zoneId = (byte)(key >> ZoneShift);
            int regionX = (short)(key >> RegionXShift);
            int regionZ = (short)key;
            for (var dx = -ViewDistance; dx <= ViewDistance; dx++)
            {
                for (var dz = -ViewDistance; dz <= ViewDistance; dz++)
                    watched.Add(RegionKey(room, zoneId, regionX + dx, regionZ + dz));
            }
        }

        var npcs = new List<NpcInstance>();
        foreach (var key in watched)
        {
            if (_npcRegions.TryGetValue(key, out var region))
            {
                foreach (var kvp in region)
                    npcs.Add(kvp.Value);
            }
        }

        return npcs;
    }

    public IEnumerable<UserSession> GetNearbyUsersForNpc(NpcInstance npc)
    {
        for (var dx = -ViewDistance; dx <= ViewDistance; dx++)
        {
            for (var dz = -ViewDistance; dz <= ViewDistance; dz++)
            {
                var key = RegionKey(npc.Room, npc.ZoneId, npc.RegionX + dx, npc.RegionZ + dz);
                if (_regions.TryGetValue(key, out var region))
                {
                    foreach (var kvp in region)
                        yield return kvp.Value;
                }
            }
        }
    }

    public bool HasNearbyUsers(NpcInstance npc)
    {
        for (var dx = -ViewDistance; dx <= ViewDistance; dx++)
        {
            for (var dz = -ViewDistance; dz <= ViewDistance; dz++)
            {
                var key = RegionKey(npc.Room, npc.ZoneId, npc.RegionX + dx, npc.RegionZ + dz);
                if (_regions.TryGetValue(key, out var region) && !region.IsEmpty)
                    return true;
            }
        }
        return false;
    }

    public Task BroadcastFromNpc(NpcInstance npc, Packet packet)
    {
        for (var dx = -ViewDistance; dx <= ViewDistance; dx++)
        {
            for (var dz = -ViewDistance; dz <= ViewDistance; dz++)
            {
                var key = RegionKey(npc.Room, npc.ZoneId, npc.RegionX + dx, npc.RegionZ + dz);
                if (_regions.TryGetValue(key, out var region))
                {
                    foreach (var kvp in region)
                        _ = kvp.Value.Client.SendPacket(packet);
                }
            }
        }

        return Task.CompletedTask;
    }

    public (int X, int Z)? UpdateNpcRegion(NpcInstance npc)
    {
        if (npc.NewRegionX == npc.RegionX && npc.NewRegionZ == npc.RegionZ)
            return null;

        var origin = (npc.RegionX, npc.RegionZ);

        var oldKey = RegionKey(npc.Room, npc.ZoneId, npc.RegionX, npc.RegionZ);
        if (_npcRegions.TryGetValue(oldKey, out var oldRegion))
            oldRegion.TryRemove(npc.UniqueId, out _);

        AddNpcToRegion(npc);
        return origin;
    }

    public void BroadcastNpcRegionShift(NpcInstance npc, int oldRegionX, int oldRegionZ, Packet outPacket, Packet? inPacket)
    {
        foreach (var user in GetUsersSeeingOnly(npc.Room, npc.ZoneId, oldRegionX, oldRegionZ, npc.RegionX, npc.RegionZ))
            _ = user.Client.SendPacket(outPacket);

        if (inPacket == null)
            return;

        foreach (var user in GetUsersSeeingOnly(npc.Room, npc.ZoneId, npc.RegionX, npc.RegionZ, oldRegionX, oldRegionZ))
            _ = user.Client.SendPacket(inPacket);
    }

    private IEnumerable<UserSession> GetUsersSeeingOnly(
        ushort room, byte zoneId, int regionX, int regionZ, int otherRegionX, int otherRegionZ)
    {
        for (var dx = -ViewDistance; dx <= ViewDistance; dx++)
        {
            for (var dz = -ViewDistance; dz <= ViewDistance; dz++)
            {
                var x = regionX + dx;
                var z = regionZ + dz;
                if (Math.Abs(x - otherRegionX) <= ViewDistance && Math.Abs(z - otherRegionZ) <= ViewDistance)
                    continue;

                if (_regions.TryGetValue(RegionKey(room, zoneId, x, z), out var region))
                {
                    foreach (var kvp in region)
                        yield return kvp.Value;
                }
            }
        }
    }

    public IEnumerable<NpcInstance> GetNearbyNpcsForNpc(NpcInstance npc)
    {
        for (var dx = -ViewDistance; dx <= ViewDistance; dx++)
        {
            for (var dz = -ViewDistance; dz <= ViewDistance; dz++)
            {
                var key = RegionKey(npc.Room, npc.ZoneId, npc.RegionX + dx, npc.RegionZ + dz);
                if (_npcRegions.TryGetValue(key, out var region))
                {
                    foreach (var kvp in region)
                        yield return kvp.Value;
                }
            }
        }
    }

    public IEnumerable<NpcInstance> GetAllNpcsInZone(byte zoneId)
    {
        return _npcs.Values.Where(n => n.ZoneId == zoneId);
    }

    public IEnumerable<NpcInstance> GetAllNpcs() => _npcs.Values;

    public IEnumerable<NpcInstance> GetAllAliveMonsters()
    {
        return _npcs.Values.Where(n => n.IsAlive && n.HasAi && NpcWorldFilter.ShouldSpawnNormally(n));
    }

    public void MarkNpcEngaged(NpcInstance npc) => _engagedNpcs[npc.UniqueId] = npc;

    public void MarkNpcIdle(NpcInstance npc) => _engagedNpcs.TryRemove(npc.UniqueId, out _);

    public IEnumerable<NpcInstance> GetEngagedNpcs() => _engagedNpcs.Values;

    public void DropAggroOn(int characterId)
    {
        var nowTicks = time.GetUtcNow().UtcTicks;
        foreach (var npc in _engagedNpcs.Values)
            npc.WithLock(engaged => ForgetTarget(engaged, characterId, nowTicks));
    }

    private static void ForgetTarget(NpcInstance npc, int characterId, long nowTicks)
    {
        if (npc.TargetUserId != characterId)
            return;

        npc.TargetUserId = 0;
        npc.IsTracing = false;
        npc.IsMoving = false;

        if (npc.State == NpcState.Casting && !npc.HealTargetIsNpc)
        {
            npc.ActiveSkillId = 0;
            npc.ActiveTargetId = 0;
            npc.CastEndTicks = 0;
        }

        if (npc.State is NpcState.Attacking or NpcState.Fighting or NpcState.Casting)
        {
            npc.State = NpcState.Returning;
            npc.StateChangeTicks = nowTicks;
        }
    }

    public static readonly TimeSpan CorpseLinger = TimeSpan.FromSeconds(30);

    public IEnumerable<NpcInstance> GetDeadNpcsReadyToRetire(long nowTicks)
    {
        return _npcs.Values.Where(n =>
            n.IsDead
            && !n.CanRespawn
            && nowTicks - n.DeathTimeTicks >= CorpseLinger.Ticks);
    }

    public IEnumerable<NpcInstance> GetDeadNpcsReadyToRespawn(long nowTicks)
    {
        return _npcs.Values.Where(n =>
            n.IsDead
            && n.CanRespawn
            && (nowTicks - n.DeathTimeTicks) >= TimeSpan.FromMilliseconds(n.RespawnDelayMs).Ticks);
    }

    public LootBundle CreateBundle(float x, float z, float y)
    {
        var bundle = new LootBundle
        {
            BundleId = Interlocked.Increment(ref _nextBundleId),
            X = x,
            Z = z,
            Y = y,
            DropTimeTicks = time.GetUtcNow().UtcTicks
        };
        _bundles[bundle.BundleId] = bundle;
        return bundle;
    }

    public LootBundle? GetBundle(int bundleId)
    {
        _bundles.TryGetValue(bundleId, out var bundle);
        return bundle;
    }

    public void RemoveBundle(int bundleId)
    {
        _bundles.TryRemove(bundleId, out _);
    }

    public bool TryClaimBundleSlot(int bundleId, int slotIndex, int expectedItemId, out LootItem? claimed)
    {
        claimed = null;
        if (!_bundles.TryGetValue(bundleId, out var bundle))
            return false;
        if (!bundle.TryClaimSlot(slotIndex, expectedItemId, out claimed))
            return false;
        if (bundle.IsEmpty())
            _bundles.TryRemove(bundleId, out _);
        return true;
    }

    public void CleanupExpiredBundles()
    {
        var now = time.GetUtcNow().UtcTicks;
        foreach (var kvp in _bundles)
        {
            if (kvp.Value.IsExpired(now))
                _bundles.TryRemove(kvp.Key, out _);
        }
    }
}
