using System.Text;
using System.Text.Json;
using LibreKO.Game.World;

namespace LibreKO.Game.Tests;

internal static class ZoneMapWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static byte[] Write(
        int vertsPerSide,
        float cellSize,
        float[] heights,
        ushort[] tiles,
        IEnumerable<ObjectEvent>? objects = null,
        IEnumerable<WarpInfo>? warps = null,
        IEnumerable<ZonePortal>? portals = null,
        IEnumerable<ZoneSafeArea>? safeAreas = null,
        IEnumerable<ZoneArena>? arenas = null,
        uint version = ZoneMapFile.Version)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(ZoneMapFile.Magic);
            writer.Write(version);
            writer.Write(vertsPerSide);
            writer.Write(cellSize);
            foreach (var height in heights)
                writer.Write(height);
            foreach (var tile in tiles)
                writer.Write(tile);

            var json = JsonSerializer.SerializeToUtf8Bytes(new
            {
                objects = objects ?? [],
                warps = warps ?? [],
                portals = portals ?? [],
                safeAreas = safeAreas ?? [],
                arenas = arenas ?? [],
            }, JsonOptions);
            writer.Write(json.Length);
            writer.Write(json);
        }

        return stream.ToArray();
    }
}
