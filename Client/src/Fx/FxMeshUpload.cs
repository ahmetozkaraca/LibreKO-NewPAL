using System.Runtime.InteropServices;
using Godot;

namespace LibreKO;

internal static class FxMeshUpload
{
    public static void Positions(ArrayMesh mesh, Vector3[] positions, ref byte[]? buffer)
    {
        var format = (RenderingServer.ArrayFormat)(long)mesh.SurfaceGetFormat(0);
        int count = positions.Length;
        int stride = (int)RenderingServer.MeshSurfaceGetFormatVertexStride(format, count);
        int offset = (int)RenderingServer.MeshSurfaceGetFormatOffset(format, count, (int)Mesh.ArrayType.Vertex);
        int size = stride * count;
        if (buffer == null || buffer.Length != size) buffer = new byte[size];
        var floats = MemoryMarshal.Cast<byte, float>(buffer.AsSpan());
        int step = stride / sizeof(float);
        int first = offset / sizeof(float);
        for (int i = 0; i < count; i++)
        {
            int at = first + i * step;
            floats[at] = positions[i].X;
            floats[at + 1] = positions[i].Y;
            floats[at + 2] = positions[i].Z;
        }
        mesh.SurfaceUpdateVertexRegion(0, 0, buffer);
    }
}
