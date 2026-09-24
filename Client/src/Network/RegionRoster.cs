using System.Collections.Generic;

namespace LibreKO.Network;

public sealed class RegionRoster
{
    public readonly List<int> Request = new();
    public readonly List<int> Drop = new();

    public static RegionRoster Diff(
        IReadOnlyList<int> listed,
        bool complete,
        IReadOnlyDictionary<int, EntitySnapshot> known,
        bool npcs,
        int selfId,
        IReadOnlySet<int> kept)
    {
        var roster = new RegionRoster();
        var visible = new HashSet<int>(listed.Count);
        foreach (int id in listed)
            if (visible.Add(id) && (!known.ContainsKey(id) || kept.Contains(id)))
                roster.Request.Add(id);

        if (!complete) return roster;
        foreach (var entity in known.Values)
        {
            if (entity.IsNpc != npcs || entity.Id == selfId) continue;
            if (visible.Contains(entity.Id) || kept.Contains(entity.Id)) continue;
            roster.Drop.Add(entity.Id);
        }
        return roster;
    }
}
