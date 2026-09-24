using System.Text.Json;
using Godot;

namespace LibreKO;

public sealed class KoObjects
{
    private const int RotationFields = 4;
    private const int EventFields = 4;

    public struct Placement
    {
        public string Name;
        public Vector3 KoPos;
        public Quaternion Rot;
        public Vector3 Scale;
        public int EventId;
        public int EventType;
        public int Belong;
        public int NpcId;
    }

    public string[] Names = System.Array.Empty<string>();
    public Vector3[] Positions = System.Array.Empty<Vector3>();
    public float[] Rotations = System.Array.Empty<float>();
    public Vector3[] Scales = System.Array.Empty<Vector3>();
    public int[] Events = System.Array.Empty<int>();

    public Placement[] Items
    {
        get
        {
            var items = new Placement[Names.Length];
            for (int i = 0; i < Names.Length; i++)
                items[i] = new Placement
                {
                    Name = Names[i],
                    KoPos = Positions[i],
                    Rot = new Quaternion(Rotations[i * 4], Rotations[i * 4 + 1], Rotations[i * 4 + 2], Rotations[i * 4 + 3]),
                    Scale = Scales[i],
                    EventId = Events[i * 4],
                    EventType = Events[i * 4 + 1],
                    Belong = Events[i * 4 + 2],
                    NpcId = Events[i * 4 + 3],
                };
            return items;
        }
    }

    public static KoObjects? LoadJson(string stem)
    {
        using var f = Godot.FileAccess.Open($"res://assets/terrain/{stem}/placements.json", Godot.FileAccess.ModeFlags.Read);
        if (f == null)
            return null;
        return Parse(f.GetBuffer((long)f.GetLength()));
    }

    public static KoObjects? Parse(byte[] json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array)
                return null;
            int cnt = root.GetArrayLength();
            var names = new string[cnt];
            var positions = new Vector3[cnt];
            var rotations = new float[cnt * RotationFields];
            var scales = new Vector3[cnt];
            var events = new int[cnt * EventFields];
            int i = 0;
            foreach (var o in root.EnumerateArray())
            {
                names[i] = o.GetProperty("name").GetString() ?? "";
                positions[i] = Vec3(o.GetProperty("p"));
                var r = o.GetProperty("r");
                for (int k = 0; k < RotationFields; k++) rotations[i * RotationFields + k] = r[k].GetSingle();
                scales[i] = Vec3(o.GetProperty("s"));
                if (o.TryGetProperty("e", out var e))
                {
                    events[i * EventFields] = e.GetInt32();
                    events[i * EventFields + 1] = o.GetProperty("et").GetInt32();
                    events[i * EventFields + 2] = o.GetProperty("b").GetInt32();
                    events[i * EventFields + 3] = o.GetProperty("n").GetInt32();
                }
                i++;
            }
            return new KoObjects
            {
                Names = names, Positions = positions, Rotations = rotations, Scales = scales, Events = events,
            };
        }
    }

    private static Vector3 Vec3(JsonElement a) => new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
}
