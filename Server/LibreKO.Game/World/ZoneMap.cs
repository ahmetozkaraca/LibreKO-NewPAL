namespace LibreKO.Game.World;

public sealed class ZoneMap
{
    public const ushort TileWalkable = 0;
    public const ushort TileBlocked = 1;
    public const ushort FirstEventTile = 2;
    public const int OutsideMap = -1;

    public const int MinVertsPerSide = 2;

    private readonly float[] _heights;
    private readonly ushort[] _tiles;
    private readonly Dictionary<int, ZonePortal> _portals;

    public ZoneMap(
        int vertsPerSide,
        float cellSize,
        float[] heights,
        ushort[] tiles,
        IEnumerable<ObjectEvent> objectEvents,
        IEnumerable<WarpInfo> warps,
        IEnumerable<ZonePortal> portals,
        IEnumerable<ZoneSafeArea>? safeAreas = null,
        IEnumerable<ZoneArena>? arenas = null)
    {
        if (vertsPerSide < MinVertsPerSide || !(cellSize > 0f))
            throw new ArgumentException("A zone map needs at least one cell of positive size.");

        var cells = vertsPerSide - 1;
        if (heights.Length != vertsPerSide * vertsPerSide || tiles.Length != cells * cells)
            throw new ArgumentException("Height or tile grid does not match the map size.");

        VertsPerSide = vertsPerSide;
        CellSize = cellSize;
        _heights = heights;
        _tiles = tiles;
        ObjectEvents = objectEvents.Where(evt => evt.Index > 0).GroupBy(evt => (int)evt.Index)
            .ToDictionary(group => group.Key, group => group.First());
        Warps = warps.Where(warp => warp.WarpId > 0).GroupBy(warp => (int)warp.WarpId)
            .ToDictionary(group => group.Key, group => group.First());
        SafeAreas = [.. safeAreas ?? []];
        Arenas = [.. (arenas ?? []).Where(arena => arena.Kind != ArenaZones.NoArena)];
        _portals = portals.Where(portal => portal.Event >= FirstEventTile).GroupBy(portal => portal.Event)
            .ToDictionary(group => group.Key, group => group.First());
    }

    public int VertsPerSide { get; }
    public int CellsPerSide => VertsPerSide - 1;
    public float CellSize { get; }
    public float Extent => CellsPerSide * CellSize;
    public IReadOnlyDictionary<int, ObjectEvent> ObjectEvents { get; }
    public IReadOnlyDictionary<int, WarpInfo> Warps { get; }
    public IReadOnlyList<ZoneSafeArea> SafeAreas { get; }
    public IReadOnlyList<ZoneArena> Arenas { get; }

    public bool Contains(float x, float z) => x >= 0f && x < Extent && z >= 0f && z < Extent;

    public float? HeightAt(float x, float z)
    {
        if (!Contains(x, z))
            return null;

        var gx = x / CellSize;
        var gz = z / CellSize;
        var cellX = Math.Min((int)gx, CellsPerSide - 1);
        var cellZ = Math.Min((int)gz, CellsPerSide - 1);
        var fx = gx - cellX;
        var fz = gz - cellZ;

        var h00 = Vertex(cellX, cellZ);
        var h10 = Vertex(cellX + 1, cellZ);
        var h01 = Vertex(cellX, cellZ + 1);
        var h11 = Vertex(cellX + 1, cellZ + 1);

        return fx + fz <= 1f
            ? h00 + (h10 - h00) * fx + (h01 - h00) * fz
            : h11 + (h01 - h11) * (1f - fx) + (h10 - h11) * (1f - fz);
    }

    public int TileAt(int cellX, int cellZ)
        => cellX < 0 || cellZ < 0 || cellX >= CellsPerSide || cellZ >= CellsPerSide
            ? OutsideMap
            : _tiles[cellZ * CellsPerSide + cellX];

    public int TileAtPosition(float x, float z)
        => TileAt((int)MathF.Floor(x / CellSize), (int)MathF.Floor(z / CellSize));

    public ZonePortal? PortalAt(float x, float z) => _portals.GetValueOrDefault(TileAtPosition(x, z));

    public ZoneSafeArea? SafeAreaAt(float x, float z) => SafeAreas.FirstOrDefault(area => area.Contains(x, z));

    public ZoneArena? ArenaAt(float x, float z) => Arenas.FirstOrDefault(arena => arena.Contains(x, z));

    public ZoneArena? Arena(byte kind) => Arenas.FirstOrDefault(arena => arena.Kind == kind);

    public static bool InCircle(float centerX, float centerZ, float radius, float x, float z)
        => (x - centerX) * (x - centerX) + (z - centerZ) * (z - centerZ) <= radius * radius;

    private float Vertex(int x, int z) => _heights[z * VertsPerSide + x];
}
