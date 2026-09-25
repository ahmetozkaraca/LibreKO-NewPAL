using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO.Crowd;

public static class BonePose
{
    public const int FloatsPerMatrix = 12;
    public const int NoParent = -1;

    public static Transform3D Local(Vector3 position, Quaternion rotation, Vector3 scale) =>
        new(new Basis(rotation) * Basis.FromScale(scale), position);

    public static int[] ParentsFirst(IReadOnlyList<int> parents)
    {
        int count = parents.Count;
        var order = new List<int>(count);
        var placed = new bool[count];
        var chain = new Stack<int>();
        for (int bone = 0; bone < count; bone++)
        {
            for (int at = bone; at >= 0 && !placed[at]; at = parents[at])
            {
                if (chain.Count > count) throw new ArgumentException("bone hierarchy has a cycle", nameof(parents));
                chain.Push(at);
            }
            while (chain.Count > 0)
            {
                int next = chain.Pop();
                placed[next] = true;
                order.Add(next);
            }
        }
        return order.ToArray();
    }

    public static void Compose(int[] order, IReadOnlyList<int> parents,
                               ReadOnlySpan<Transform3D> locals, Span<Transform3D> globals)
    {
        foreach (int bone in order)
        {
            int parent = parents[bone];
            globals[bone] = parent == NoParent ? locals[bone] : globals[parent] * locals[bone];
        }
    }

    public static void Write(in Transform3D t, Span<float> into)
    {
        var b = t.Basis;
        into[0] = b.X.X; into[1] = b.Y.X; into[2] = b.Z.X; into[3] = t.Origin.X;
        into[4] = b.X.Y; into[5] = b.Y.Y; into[6] = b.Z.Y; into[7] = t.Origin.Y;
        into[8] = b.X.Z; into[9] = b.Y.Z; into[10] = b.Z.Z; into[11] = t.Origin.Z;
    }

    public static Transform3D Read(ReadOnlySpan<float> from) => new(
        new Basis(new Vector3(from[0], from[4], from[8]),
                  new Vector3(from[1], from[5], from[9]),
                  new Vector3(from[2], from[6], from[10])),
        new Vector3(from[3], from[7], from[11]));
}
