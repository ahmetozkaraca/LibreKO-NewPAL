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

    private sealed class Link
    {
        public Node3D? Parent;
        public Transform3D Local;
        public bool Moving;
        public double CheckAt;
    }

    private static readonly Dictionary<Node3D, Transform3D> Nodes = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<(Skeleton3D Skeleton, int Bone), Transform3D> Bones = new(BoneKeyComparer.Instance);
    private static readonly Dictionary<Node3D, Link> Links = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<(Skeleton3D Skeleton, int Bone), BoneAttachment3D> Anchors = new(BoneKeyComparer.Instance);
    private static readonly List<Node3D> Stale = new();
    private static readonly List<(Skeleton3D Skeleton, int Bone)> StaleAnchors = new();
    private static double _pruneAt;

    public static IFxAnchorSource? Source { get; set; }

    public static void BeginFrame()
    {
        Nodes.Clear();
        Bones.Clear();
        if (FxClock.Now < _pruneAt) return;
        _pruneAt = FxClock.Now + PruneSeconds;
        Prune();
    }

    public static void Forget()
    {
        Nodes.Clear();
        Bones.Clear();
        Links.Clear();
    }

    public static bool Covers(Node3D node) => Source != null && Source.TryAnchor(node, out _);

    public static bool Rooted(Node3D node) => Covers(node) || LinkOf(node).Parent != null;

    public static Transform3D Global(Node3D node)
    {
        if (Nodes.TryGetValue(node, out var cached)) return cached;
        Transform3D global;
        if (Source != null && Source.TryAnchor(node, out var anchored)) global = anchored;
        else
        {
            var link = LinkOf(node);
            global = link.Parent != null && GodotObject.IsInstanceValid(link.Parent)
                ? Global(link.Parent) * (link.Moving ? node.Transform : link.Local)
                : node.GlobalTransform;
        }
        Nodes[node] = global;
        return global;
    }

    public static Transform3D Bone(Skeleton3D skeleton, int bone)
    {
        if (Bones.TryGetValue((skeleton, bone), out var cached)) return cached;
        var global = Global(skeleton) * (AnchorOf(skeleton, bone, out var anchor) ? anchor.Transform : skeleton.GetBoneGlobalPose(bone));
        Bones[(skeleton, bone)] = global;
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

    private static Link LinkOf(Node3D node)
    {
        double now = FxClock.Now;
        if (Links.TryGetValue(node, out var link) && now < link.CheckAt) return link;
        link ??= new Link();
        Links[node] = link;
        link.CheckAt = now + LinkRefreshSeconds * (1.0 + GD.Randf());
        link.Parent = null;
        if (node == FxSystem.LocalBody || node.TopLevel) return link;
        var parent = node.GetParentOrNull<Node3D>();
        if (parent == null || !Rooted(parent)) return link;
        link.Parent = parent;
        link.Moving = node is BoneAttachment3D;
        link.Local = node.Transform;
        return link;
    }

    private static void Prune()
    {
        Stale.Clear();
        foreach (var node in Links.Keys)
            if (!GodotObject.IsInstanceValid(node)) Stale.Add(node);
        foreach (var node in Stale) Links.Remove(node);
        Stale.Clear();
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
