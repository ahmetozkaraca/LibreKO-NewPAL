using Godot;

namespace LibreKO;

public partial class BlipLayer : Node2D
{
    private const string ShaderName = "map_blip";
    private const float HalfQuad = 0.5f;
    private const float BoundsExtent = 1e5f;

    private readonly MultiMesh _multimesh;
    private int _allocated;

    public BlipLayer()
    {
        _multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform2D,
            UseColors = true,
            UseCustomData = true,
            Mesh = Quad(),
            CustomAabb = new Aabb(new Vector3(-BoundsExtent, -BoundsExtent, -1f),
                                  new Vector3(BoundsExtent * 2f, BoundsExtent * 2f, 2f)),
        };
        AddChild(new MultiMeshInstance2D { Multimesh = _multimesh, Material = Shaders.Material(ShaderName) });
    }

    public void Show(BlipPacker packer)
    {
        var rid = _multimesh.GetRid();
        if (_allocated != packer.Capacity)
        {
            _allocated = packer.Capacity;
            _multimesh.InstanceCount = _allocated;
        }
        if (packer.Count > 0) RenderingServer.MultimeshSetBuffer(rid, packer.Buffer);
        _multimesh.VisibleInstanceCount = packer.Count;
    }

    private static ArrayMesh Quad()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new[]
        {
            new Vector2(-HalfQuad, -HalfQuad), new Vector2(HalfQuad, -HalfQuad),
            new Vector2(HalfQuad, HalfQuad), new Vector2(-HalfQuad, HalfQuad),
        };
        arrays[(int)Mesh.ArrayType.TexUV] = new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
