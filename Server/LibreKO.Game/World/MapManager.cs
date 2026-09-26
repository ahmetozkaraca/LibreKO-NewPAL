using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using Microsoft.Extensions.Logging;

namespace LibreKO.Game.World;

public class MapManager(ILogger<MapManager> logger)
{
    private readonly Dictionary<short, ZoneMap> _zoneMaps = [];
    private readonly Dictionary<short, Dictionary<short, GameEventData>> _zoneEvents = [];

    public void LoadAll(IGameDataService gameData, string mapDirectory)
    {
        var files = new Dictionary<string, ZoneMap?>(StringComparer.OrdinalIgnoreCase);

        foreach (var (zoneId, zoneInfo) in gameData.ZoneInfoTable)
        {
            var mapName = zoneInfo.SmdName?.Trim();
            if (string.IsNullOrEmpty(mapName))
                continue;

            if (!files.TryGetValue(mapName, out var map))
            {
                map = ZoneMapFile.Load(Path.Combine(mapDirectory, mapName));
                files[mapName] = map;
                if (map == null)
                    logger.LogWarning("Map {MapName} for zone {ZoneId} is missing or is not a zone map", mapName, zoneId);
            }

            if (map != null)
                Add(zoneId, map);
        }

        logger.LogInformation("Loaded {Count}/{Total} zone maps from {Dir}",
            _zoneMaps.Count, gameData.ZoneInfoTable.Count, mapDirectory);

        int eventCount = 0;
        foreach (var (zoneId, _) in gameData.ZoneInfoTable)
        {
            var events = gameData.GameEventsByZone[(byte)zoneId];
            var dict = new Dictionary<short, GameEventData>();
            foreach (var ev in events)
            {
                dict[ev.EventNum] = ev;
                eventCount++;
            }
            if (dict.Count > 0)
                _zoneEvents[zoneId] = dict;
        }
        logger.LogInformation("Loaded {Count} zone events across {ZoneCount} zones",
            eventCount, _zoneEvents.Count);
    }

    internal void Add(short zoneId, ZoneMap map) => _zoneMaps[zoneId] = map;

    public ZoneMap? GetMap(short zoneId)
    {
        return _zoneMaps.GetValueOrDefault(zoneId);
    }

    public float GetHeight(short zoneId, float x, float z)
    {
        return GetGroundHeight(zoneId, x, z) ?? 0f;
    }

    public float? GetGroundHeight(short zoneId, float x, float z)
    {
        return GetMap(zoneId)?.HeightAt(x, z);
    }

    public bool IsValidPosition(short zoneId, float x, float z)
    {
        var map = GetMap(zoneId);
        return map?.Contains(x, z) ?? true;
    }

    public bool IsMovable(short zoneId, float x, float z)
    {
        var map = GetMap(zoneId);
        if (map == null) return true;
        return map.TileAtPosition(x, z) == ZoneMap.TileWalkable;
    }

    public ObjectEvent? GetObjectEvent(short zoneId, int objectIndex)
    {
        var map = GetMap(zoneId);
        return map?.ObjectEvents.GetValueOrDefault(objectIndex);
    }

    public IReadOnlyCollection<ObjectEvent> GetObjectEvents(short zoneId)
    {
        var map = GetMap(zoneId);
        return map?.ObjectEvents.Values.ToArray() ?? [];
    }

    public WarpInfo? GetWarp(short zoneId, int warpId)
    {
        var map = GetMap(zoneId);
        return map?.Warps.GetValueOrDefault(warpId);
    }

    public IReadOnlyList<WarpInfo> GetWarpList(short zoneId, int warpGroup)
    {
        var map = GetMap(zoneId);
        if (map == null)
            return [];

        return [.. map.Warps.Values
            .Where(warp => warp.Group == warpGroup)
            .OrderBy(warp => warp.WarpId)];
    }

    public IReadOnlyList<WarpInfo> GetWarpGateList(short zoneId, ObjectEvent gate)
        => GetWarpList(zoneId, gate.ControlNpcId);

    public ZonePortal? GetPortal(short zoneId, float x, float z)
    {
        return GetMap(zoneId)?.PortalAt(x, z);
    }

    public ZoneSafeArea? GetSafeArea(short zoneId, float x, float z)
    {
        return GetMap(zoneId)?.SafeAreaAt(x, z);
    }

    public byte GetArenaId(short zoneId, float x, float z)
    {
        return GetMap(zoneId)?.ArenaAt(x, z)?.Kind ?? ArenaZones.NoArena;
    }

    public ZoneArena? GetArena(short zoneId, byte arenaId)
    {
        return GetMap(zoneId)?.Arena(arenaId);
    }

    public GameEventData? GetZoneEvent(short zoneId, short eventNum)
    {
        if (_zoneEvents.TryGetValue(zoneId, out var events))
            return events.GetValueOrDefault(eventNum);
        return null;
    }

    public GameEventData? CheckEvent(short zoneId, float x, float z)
    {
        var map = GetMap(zoneId);
        if (map == null) return null;

        int eventId = map.TileAtPosition(x, z);
        if (eventId < ZoneMap.FirstEventTile) return null;

        return GetZoneEvent(zoneId, (short)eventId);
    }
}
