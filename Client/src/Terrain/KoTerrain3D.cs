using System.Collections.Generic;
using System.Text.Json;
using Godot;
using FileAccess = Godot.FileAccess;

namespace LibreKO;

public sealed class KoTerrain3D
{
    public const string DescriptorName = "terrain3d.json";
    public const string MaterialDir = "res://assets/original/ground3d/";
    public const string MaterialIndex = MaterialDir + "materials.json";
    public const int MaxLayers = 32;
    public const int DefaultRegionSize = 512;
    public const int DefaultMeshSize = 64;
    public const int DefaultMeshLods = 7;

    public readonly record struct Layer(string Name, string Albedo, string Normal, float MetresPerRepeat,
        Color Tint, float NormalDepth, float Roughness, float DetileRotation, float DetileShift);

    public readonly record struct Apron(string File, float CellSize, float OriginX, float OriginZ, float Blend,
        int BaseLayer, int SteepLayer, float SlopeLow, float SlopeHigh);

    public readonly record struct ShaderParam(string Name, float[] Numbers, bool? Flag);

    public float CellSize;
    public int RegionSize = DefaultRegionSize;
    public int MeshSize = DefaultMeshSize;
    public int MeshLods = DefaultMeshLods;
    public string Control = "";
    public string ColorMap = "";
    public Apron? Border;
    public Layer[] Layers = System.Array.Empty<Layer>();
    public ShaderParam[] Shader = System.Array.Empty<ShaderParam>();

    public static string Folder(string stem) => $"res://assets/terrain/{stem}/";

    public static KoTerrain3D? Load(string stem)
    {
        var zone = ReadAll(Folder(stem) + DescriptorName);
        var materials = ReadAll(MaterialIndex);
        return zone == null || materials == null ? null : Parse(zone, materials);
    }

    public static float? CellSizeOf(string stem)
    {
        var zone = ReadAll(Folder(stem) + DescriptorName);
        return zone == null ? null : ParseCellSize(zone);
    }

    private static byte[]? ReadAll(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        return f?.GetBuffer((long)f.GetLength());
    }

    public static float? ParseCellSize(byte[] zoneJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(zoneJson);
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                   doc.RootElement.TryGetProperty("cellSize", out var c) && c.TryGetSingle(out float cell) && cell > 0f
                ? cell
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static KoTerrain3D? Parse(byte[] zoneJson, byte[] materialsJson)
    {
        try
        {
            using var zone = JsonDocument.Parse(zoneJson);
            using var mats = JsonDocument.Parse(materialsJson);
            return Parse(zone.RootElement, IndexMaterials(mats.RootElement));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    private static Dictionary<string, JsonElement> IndexMaterials(JsonElement root)
    {
        var byName = new Dictionary<string, JsonElement>();
        foreach (var m in root.GetProperty("materials").EnumerateArray())
            byName[m.GetProperty("name").GetString()!] = m.Clone();
        return byName;
    }

    private static KoTerrain3D? Parse(JsonElement z, Dictionary<string, JsonElement> materials)
    {
        float cell = z.GetProperty("cellSize").GetSingle();
        if (!(cell > 0f)) return null;
        var names = z.GetProperty("layers");
        int count = names.GetArrayLength();
        if (count == 0 || count > MaxLayers) return null;
        var layers = new Layer[count];
        int i = 0;
        foreach (var n in names.EnumerateArray())
        {
            if (!materials.TryGetValue(n.GetString() ?? "", out var m)) return null;
            float repeat = m.GetProperty("metresPerRepeat").GetSingle();
            if (!(repeat > 0f)) return null;
            layers[i++] = new Layer(
                m.GetProperty("name").GetString()!,
                m.GetProperty("albedo").GetString()!,
                m.GetProperty("normal").GetString()!,
                repeat,
                Tint(m),
                Number(m, "normalDepth", 1f),
                Number(m, "roughness", 0f),
                Number(m, "detileRotation", 0f),
                Number(m, "detileShift", 0f));
        }

        var t = new KoTerrain3D
        {
            CellSize = cell,
            RegionSize = (int)Number(z, "regionSize", DefaultRegionSize),
            MeshSize = (int)Number(z, "meshSize", DefaultMeshSize),
            MeshLods = (int)Number(z, "meshLods", DefaultMeshLods),
            Control = z.GetProperty("control").GetString() ?? "",
            ColorMap = z.TryGetProperty("color", out var col) ? col.GetString() ?? "" : "",
            Layers = layers,
            Shader = ShaderParams(z),
        };
        if (z.TryGetProperty("apron", out var a) && a.ValueKind == JsonValueKind.Object)
        {
            var apron = new Apron(a.GetProperty("file").GetString() ?? "", a.GetProperty("cellSize").GetSingle(),
                a.GetProperty("originX").GetSingle(), a.GetProperty("originZ").GetSingle(), Number(a, "blend", 0f),
                (int)Number(a, "baseLayer", 0f), (int)Number(a, "steepLayer", 0f), Number(a, "slopeLow", 0f),
                Number(a, "slopeHigh", 1f));
            if (apron.File.Length == 0 || !(apron.CellSize > 0f) || !(apron.SlopeHigh > apron.SlopeLow) ||
                apron.BaseLayer < 0 || apron.SteepLayer < 0 || apron.BaseLayer >= count || apron.SteepLayer >= count)
                return null;
            t.Border = apron;
        }
        return t.Control.Length > 0 && t.RegionSize > 0 ? t : null;
    }

    private static float Number(JsonElement o, string key, float fallback) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : fallback;

    private static Color Tint(JsonElement m)
    {
        if (!m.TryGetProperty("tint", out var t) || t.ValueKind != JsonValueKind.Array || t.GetArrayLength() < 3)
            return Colors.White;
        return new Color(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle());
    }

    private static ShaderParam[] ShaderParams(JsonElement z)
    {
        if (!z.TryGetProperty("shader", out var s) || s.ValueKind != JsonValueKind.Object)
            return System.Array.Empty<ShaderParam>();
        var list = new List<ShaderParam>();
        foreach (var p in s.EnumerateObject())
        {
            switch (p.Value.ValueKind)
            {
                case JsonValueKind.True:
                case JsonValueKind.False:
                    list.Add(new ShaderParam(p.Name, System.Array.Empty<float>(), p.Value.GetBoolean()));
                    break;
                case JsonValueKind.Number:
                    list.Add(new ShaderParam(p.Name, new[] { p.Value.GetSingle() }, null));
                    break;
                case JsonValueKind.Array:
                    var values = new float[p.Value.GetArrayLength()];
                    int k = 0;
                    foreach (var v in p.Value.EnumerateArray()) values[k++] = v.GetSingle();
                    list.Add(new ShaderParam(p.Name, values, null));
                    break;
            }
        }
        return list.ToArray();
    }
}
