using Godot;

namespace LibreKO.Domain;

public partial class GameData : Node
{
    private const string NamesPath = "res://assets/original/data/npc_names.json";

    public static GameData I { get; private set; } = null!;

    private NpcNameTable _names = NpcNameTable.Empty;

    public override void _Ready()
    {
        I = this;
        _names = LoadNames();
    }

    public string NpcName(int npcId, bool isMonster)
    {
        if (_names.TryGet(npcId, isMonster, out var name))
            return name;
        return (isMonster ? "Mob #" : "NPC #") + npcId;
    }

    private static NpcNameTable LoadNames()
    {
        using var file = Godot.FileAccess.Open(NamesPath, Godot.FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"[names] missing {NamesPath} (run Tools/ContentForge/data/build_npcs.py)");
            return NpcNameTable.Empty;
        }
        return NpcNameTable.Parse(file.GetAsText());
    }
}
