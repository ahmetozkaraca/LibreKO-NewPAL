using Godot;
using FileAccess = Godot.FileAccess;

namespace LibreKO;

public static class OriginalModels
{
    public const string Dir = "res://assets/original/objects/";
    private const string Ext = ".glb";

    public static string PathOf(string key) => Dir + key + Ext;

    public static PackedScene? Load(string key)
    {
        using var f = FileAccess.Open(PathOf(key), FileAccess.ModeFlags.Read);
        if (f == null)
            return null;
        var doc = new GltfDocument();
        var state = new GltfState();
        if (doc.AppendFromBuffer(f.GetBuffer((long)f.GetLength()), "", state) != Error.Ok)
            return null;
        if (doc.GenerateScene(state) is not Node3D root)
            return null;
        Prepare(root, root);
        var scene = new PackedScene();
        bool packed = scene.Pack(root) == Error.Ok;
        root.Free();
        return packed ? scene : null;
    }

    private static void Prepare(Node node, Node owner)
    {
        foreach (Node child in node.Kids())
        {
            child.Owner = owner;
            if (child is MeshInstance3D { Mesh: { } mesh })
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                    if (mesh.SurfaceGetMaterial(s) is StandardMaterial3D material)
                        material.VertexColorUseAsAlbedo = true;
            Prepare(child, owner);
        }
    }
}
