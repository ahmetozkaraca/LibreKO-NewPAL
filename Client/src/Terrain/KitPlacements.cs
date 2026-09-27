using System;
using System.Text.Json;
using Godot;
using FileAccess = Godot.FileAccess;

namespace LibreKO;

public sealed class KitPlacements
{
    public const int FlagGrounded = 1;
    public const int FlagStructure = 2;
    public const int FlagDetail = 4;
    public const string LanternFx = "o_amb_torch";
    public const float LanternScale = 0.35f;
    private const int PieceField = 0;
    private const int XField = 1;
    private const int YField = 2;
    private const int ZField = 3;
    private const int YawField = 4;
    private const int ScaleField = 5;
    private const int FlagsField = 6;
    private const int ItemFields = 7;
    private const int Axes = 3;
    private const string FileName = "city.json";

    public readonly record struct Placement(int Piece, Vector3 Pos, float Yaw, Vector3 Scale, int Flags)
    {
        public bool Grounded => (Flags & FlagGrounded) != 0;

        public SceneryBuilder.SceneryClass Class => (Flags & FlagStructure) != 0
            ? SceneryBuilder.SceneryClass.Structure
            : (Flags & FlagDetail) != 0 ? SceneryBuilder.SceneryClass.Detail : SceneryBuilder.SceneryClass.Prop;

        public Quaternion Rotation => new(Vector3.Up, Yaw);
    }

    public string[] Pieces = Array.Empty<string>();
    public Placement[] Items = Array.Empty<Placement>();
    public Vector3[] Lights = Array.Empty<Vector3>();

    public string KeyOf(Placement p) => KitModels.KeyOf(Pieces[p.Piece]);

    public KoFxPlacements.Placement[] LanternPlacements()
    {
        var out_ = new KoFxPlacements.Placement[Lights.Length];
        for (int i = 0; i < Lights.Length; i++)
            out_[i] = new KoFxPlacements.Placement
            {
                Fx = LanternFx, KoPos = Lights[i], Rot = Quaternion.Identity, Scale = LanternScale,
            };
        return out_;
    }

    public static KitPlacements? Load(string stem)
    {
        using var f = FileAccess.Open($"res://assets/terrain/{stem}/{FileName}", FileAccess.ModeFlags.Read);
        if (f == null)
            return null;
        return Parse(f.GetBuffer((long)f.GetLength()));
    }

    public static KitPlacements? Parse(byte[] json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("pieces", out var pieces) || pieces.ValueKind != JsonValueKind.Array
                || !root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                return null;
            var names = new string[pieces.GetArrayLength()];
            int n = 0;
            foreach (var p in pieces.EnumerateArray())
                names[n++] = p.GetString() ?? "";
            var placed = new Placement[items.GetArrayLength()];
            n = 0;
            foreach (var it in items.EnumerateArray())
            {
                if (it.ValueKind != JsonValueKind.Array || it.GetArrayLength() != ItemFields)
                    return null;
                int piece = it[PieceField].GetInt32();
                if (piece < 0 || piece >= names.Length)
                    return null;
                var s = it[ScaleField];
                if (s.GetArrayLength() != Axes)
                    return null;
                placed[n++] = new Placement(piece,
                    new Vector3(it[XField].GetSingle(), it[YField].GetSingle(), it[ZField].GetSingle()),
                    it[YawField].GetSingle(), new Vector3(s[0].GetSingle(), s[1].GetSingle(), s[2].GetSingle()),
                    it[FlagsField].GetInt32());
            }
            var lights = Array.Empty<Vector3>();
            if (root.TryGetProperty("lights", out var l) && l.ValueKind == JsonValueKind.Array)
            {
                lights = new Vector3[l.GetArrayLength()];
                n = 0;
                foreach (var p in l.EnumerateArray())
                    lights[n++] = new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle());
            }
            return new KitPlacements { Pieces = names, Items = placed, Lights = lights };
        }
    }
}
