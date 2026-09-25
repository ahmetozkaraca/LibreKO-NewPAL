using System.Collections.Generic;
using Godot;

namespace LibreKO;

public interface IFxAnchorSource
{
    bool TryAnchor(Node3D node, out Transform3D world);
}

internal static class FxFollow
{
    private static readonly Dictionary<Node3D, Transform3D> Nodes = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<(Skeleton3D Skeleton, int Bone), Transform3D> Bones = new(BoneKeyComparer.Instance);

    public static IFxAnchorSource? Source { get; set; }

    public static void BeginFrame()
    {
        Nodes.Clear();
        Bones.Clear();
    }

    public static bool Covers(Node3D node) => Source != null && Source.TryAnchor(node, out _);

    public static Transform3D Global(Node3D node)
    {
        if (Nodes.TryGetValue(node, out var cached)) return cached;
        if (Source == null || !Source.TryAnchor(node, out var global)) global = node.GlobalTransform;
        Nodes[node] = global;
        return global;
    }

    public static Transform3D Bone(Skeleton3D skeleton, int bone)
    {
        if (Bones.TryGetValue((skeleton, bone), out var cached)) return cached;
        var global = Global(skeleton) * skeleton.GetBoneGlobalPose(bone);
        Bones[(skeleton, bone)] = global;
        return global;
    }

    private sealed class BoneKeyComparer : IEqualityComparer<(Skeleton3D Skeleton, int Bone)>
    {
        public static readonly BoneKeyComparer Instance = new();

        public bool Equals((Skeleton3D Skeleton, int Bone) a, (Skeleton3D Skeleton, int Bone) b) =>
            ReferenceEquals(a.Skeleton, b.Skeleton) && a.Bone == b.Bone;

        public int GetHashCode((Skeleton3D Skeleton, int Bone) key) =>
            System.HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Skeleton), key.Bone);
    }
}
