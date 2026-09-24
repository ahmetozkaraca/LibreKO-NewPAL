using System.Collections.Generic;
using Godot;

namespace LibreKO;

public static class KoScenery
{
    public static Node3D? Build(Terrain terrain, Vector3 centreKo, float radius)
    {
        var objs = KoObjects.LoadJson(terrain.ZoneStem);
        if (objs == null)
            return null;

        float radiusSq = radius * radius;
        var items = new List<SceneryBuilder.Item>();
        foreach (var o in objs.Items)
        {
            if (radius > 0f)
            {
                float dx = o.KoPos.X - centreKo.X;
                float dz = o.KoPos.Z - centreKo.Z;
                if (dx * dx + dz * dz > radiusSq)
                    continue;
            }
            items.Add(new SceneryBuilder.Item
            {
                Key = World.SafeModelName(o.Name),
                Xform = SceneryBuilder.PlacementTransform(terrain, o.KoPos, o.Rot, o.Scale),
            });
        }

        var root = new SceneryBuilder { Name = "Scenery", DistanceCulling = false };
        root.Build(items);
        return root;
    }
}
