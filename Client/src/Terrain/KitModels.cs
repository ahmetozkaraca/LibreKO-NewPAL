using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public static class KitModels
{
    public const string KeyPrefix = "kits/";
    private const string Dir = "res://assets/original/";
    private const string Ext = ".gltf";

    public static string KeyOf(string piece) => KeyPrefix + piece;

    public static bool IsKit(string key) => key.StartsWith(KeyPrefix, StringComparison.Ordinal);

    public static string PathOf(string key) => Dir + key + Ext;

    public static List<SceneryBuilder.Item> Items(Terrain terrain, KitPlacements kit)
    {
        var items = new List<SceneryBuilder.Item>(kit.Items.Length);
        foreach (var p in kit.Items)
        {
            var pos = p.Pos;
            if (p.Grounded && terrain.SampleHeight(pos.X, pos.Z, out float ground))
                pos.Y += ground;
            items.Add(new SceneryBuilder.Item
            {
                Key = kit.KeyOf(p),
                Xform = SceneryBuilder.PlacementTransform(terrain, pos, p.Rotation, p.Scale),
                Class = p.Class,
            });
        }
        return items;
    }

    public static void UseVertexColors(Mesh mesh)
    {
        if (mesh is not ArrayMesh array)
            return;
        for (int s = 0; s < array.GetSurfaceCount(); s++)
            if ((array.SurfaceGetFormat(s) & Mesh.ArrayFormat.FormatColor) != 0
                && array.SurfaceGetMaterial(s) is BaseMaterial3D material)
                material.VertexColorUseAsAlbedo = true;
    }
}
