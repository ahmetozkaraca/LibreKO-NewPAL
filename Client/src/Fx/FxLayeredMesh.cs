using Godot;

namespace LibreKO;

internal static class FxLayeredMesh
{
    private const int TangentWidth = 4;

    public static Godot.Collections.Array Stack(Godot.Collections.Array source, int layers)
    {
        var verts = source[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        int count = verts.Length;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = FxLayers.Repeat(verts, layers);
        if (source[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array)
            arrays[(int)Mesh.ArrayType.Normal] = FxLayers.Repeat(source[(int)Mesh.ArrayType.Normal].AsVector3Array(), layers);
        if (source[(int)Mesh.ArrayType.Tangent].VariantType == Variant.Type.PackedFloat32Array
            && source[(int)Mesh.ArrayType.Tangent].AsFloat32Array() is { } tangents && tangents.Length == count * TangentWidth)
            arrays[(int)Mesh.ArrayType.Tangent] = FxLayers.Repeat(tangents, layers);
        if (source[(int)Mesh.ArrayType.Color].VariantType == Variant.Type.PackedColorArray)
            arrays[(int)Mesh.ArrayType.Color] = FxLayers.Repeat(source[(int)Mesh.ArrayType.Color].AsColorArray(), layers);
        if (source[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.PackedVector2Array)
            arrays[(int)Mesh.ArrayType.TexUV] = FxLayers.Repeat(source[(int)Mesh.ArrayType.TexUV].AsVector2Array(), layers);
        arrays[(int)Mesh.ArrayType.TexUV2] = FxLayers.LayerIds(count, layers);
        var indices = source[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array
            ? source[(int)Mesh.ArrayType.Index].AsInt32Array()
            : FxLayers.Sequence(count);
        arrays[(int)Mesh.ArrayType.Index] = FxLayers.Indices(indices, count, layers);
        return arrays;
    }
}
