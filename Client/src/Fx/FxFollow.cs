using System.Collections.Generic;
using Godot;

namespace LibreKO;

public interface IFxAnchorSource
{
    bool TryAnchor(Node3D node, out Transform3D world);
}

internal static class FxFollow
{
    private const double LinkRefreshSeconds = 1.0;
    private const double PruneSeconds = 5.0;

    private const string AnchorPrefix = "fx_bone_";

    private sealed class SceneNodes : IFxLinkNodes<Node3D>
    {
        public double Now => FxClock.Now;

        public double RefreshAfter() => LinkRefreshSeconds * (1.0 + GD.Randf());

        public bool Valid(Node3D node) => GodotObject.IsInstanceValid(node);

        public bool TryAnchor(Node3D node, out Transform3D world)
        {
            world = default;
            return Source != null && Source.TryAnchor(node, out world);
        }

        public Node3D? LinkParent(Node3D node) =>
            node == FxSystem.LocalBody || node.TopLevel ? null : node.GetParentOrNull<Node3D>();

        public bool Moves(Node3D node) => node is BoneAttachment3D;

        public Transform3D Local(Node3D node) => node.Transform;

        public Transform3D World(Node3D node) => node.GlobalTransform;
    }

    private static readonly FxLinks<Node3D> Links = new(new SceneNodes());
    private static readonly FxFrameCache<(Skeleton3D Skeleton, int Bone), Transform3D> Bones = new(BoneKeyComparer.Instance);
    private static readonly Dictionary<(Skeleton3D Skeleton, int Bone), BoneAttachment3D> Anchors = new(BoneKeyComparer.Instance);
    private static readonly List<(Skeleton3D Skeleton, int Bone)> StaleAnchors = new();
    private static double _pruneAt;

    public static IFxAnchorSource? Source { get; set; }

    public static void BeginFrame()
    {
        Links.BeginFrame();
        Bones.Begin();
        if (FxClock.Now < _pruneAt) return;
        _pruneAt = FxClock.Now + PruneSeconds;
        Prune();
    }

    public static void EndFrame()
    {
        Links.EndFrame();
        Bones.End();
    }

    public static void Forget()
    {
        Bones.Clear();
        Links.ForgetAll();
    }

    public static void Forget(Node3D moved)
    {
        Bones.Clear();
        Links.Forget(moved);
    }

    public static void DropAnchors(Skeleton3D skeleton)
    {
        StaleAnchors.Clear();
        foreach (var key in Anchors.Keys)
            if (ReferenceEquals(key.Skeleton, skeleton)) StaleAnchors.Add(key);
        foreach (var key in StaleAnchors) Anchors.Remove(key);
        StaleAnchors.Clear();
    }

    public static bool Rooted(Node3D node) => Links.Rooted(node);

    public static Transform3D Global(Node3D node) => Links.Global(node);

    public static Transform3D Bone(Skeleton3D skeleton, int bone)
    {
        if (Bones.TryGet((skeleton, bone), out var cached)) return cached;
        var global = Global(skeleton) * (AnchorOf(skeleton, bone, out var anchor) ? anchor.Transform : skeleton.GetBoneGlobalPose(bone));
        Bones.Store((skeleton, bone), global);
        return global;
    }

    private static bool AnchorOf(Skeleton3D skeleton, int bone, out BoneAttachment3D anchor)
    {
        if (Anchors.TryGetValue((skeleton, bone), out anchor!) && GodotObject.IsInstanceValid(anchor)) return true;
        anchor = new BoneAttachment3D { Name = AnchorPrefix + bone };
        skeleton.AddChild(anchor);
        anchor.BoneIdx = bone;
        Anchors[(skeleton, bone)] = anchor;
        return false;
    }

    private static void Prune()
    {
        Links.Prune();
        StaleAnchors.Clear();
        foreach (var (key, anchor) in Anchors)
            if (!GodotObject.IsInstanceValid(key.Skeleton) || !GodotObject.IsInstanceValid(anchor)) StaleAnchors.Add(key);
        foreach (var key in StaleAnchors) Anchors.Remove(key);
        StaleAnchors.Clear();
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
