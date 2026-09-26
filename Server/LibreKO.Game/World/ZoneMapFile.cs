using System.Text;
using System.Text.Json;

namespace LibreKO.Game.World;

public static class ZoneMapFile
{
    public const uint Version = 1;

    public static ReadOnlySpan<byte> Magic => "ZMAP"u8;

    private const int MaxVertsPerSide = 4097;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static ZoneMap? Load(string filePath)
    {
        if (!File.Exists(filePath))
            return null;

        try
        {
            return Parse(File.ReadAllBytes(filePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static ZoneMap? Parse(byte[] data)
    {
        using var reader = new BinaryReader(new MemoryStream(data, writable: false), Encoding.UTF8);
        try
        {
            if (!reader.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic) || reader.ReadUInt32() != Version)
                return null;

            var vertsPerSide = reader.ReadInt32();
            var cellSize = reader.ReadSingle();
            if (vertsPerSide < ZoneMap.MinVertsPerSide || vertsPerSide > MaxVertsPerSide || !(cellSize > 0f))
                return null;

            var heights = new float[vertsPerSide * vertsPerSide];
            for (var i = 0; i < heights.Length; i++)
                heights[i] = reader.ReadSingle();

            var cells = vertsPerSide - 1;
            var tiles = new ushort[cells * cells];
            for (var i = 0; i < tiles.Length; i++)
                tiles[i] = reader.ReadUInt16();

            var jsonLength = reader.ReadInt32();
            var json = reader.ReadBytes(jsonLength);
            if (jsonLength < 0 || json.Length != jsonLength)
                return null;

            var entries = JsonSerializer.Deserialize<Entries>(json, JsonOptions) ?? new Entries();
            foreach (var objectEvent in entries.Objects)
                objectEvent.Life = ObjectEvent.Alive;

            return new ZoneMap(
                vertsPerSide, cellSize, heights, tiles,
                entries.Objects, entries.Warps, entries.Portals, entries.SafeAreas, entries.Arenas);
        }
        catch (Exception ex) when (ex is EndOfStreamException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    private sealed class Entries
    {
        public List<ObjectEvent> Objects { get; set; } = [];
        public List<WarpInfo> Warps { get; set; } = [];
        public List<ZonePortal> Portals { get; set; } = [];
        public List<ZoneSafeArea> SafeAreas { get; set; } = [];
        public List<ZoneArena> Arenas { get; set; } = [];
    }
}
