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
        public FxLocalWatch Watch;
        public double CheckAt;
    }

    private static readonly FxFrameCache<Node3D, Transform3D> Nodes = new(ReferenceEqualityComparer.Instance);
    private static readonly FxFrameCache<(Skeleton3D Skeleton, int Bone), Transform3D> Bones = new(BoneKeyComparer.Instance);
    private static readonly Dictionary<Node3D, Link> Links = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<(Skeleton3D Skeleton, int Bone), BoneAttachment3D> Anchors = new(BoneKeyComparer.Instance);
    private static readonly List<Node3D> Stale = new();
    private static readonly Stack<Link> FreeLinks = new();
    private static readonly List<(Skeleton3D Skeleton, int Bone)> StaleAnchors = new();
    private static double _pruneAt;

    public static IFxAnchorSource? Source { get; set; }

    public static void BeginFrame()
    {
        Nodes.Begin();
        Bones.Begin();
        if (FxClock.Now < _pruneAt) return;
        _pruneAt = FxClock.Now + PruneSeconds;
        Prune();
    }

    public static void EndFrame()
    {
        Nodes.End();
        Bones.End();
    }

    public static void Forget()
    {
        Nodes.Clear();
        Bones.Clear();
        foreach (var link in Links.Values) Recycle(link);
        Links.Clear();
    }

    private static void Recycle(Link link)
    {
        link.Parent = null;
        link.Watch = default;
        FreeLinks.Push(link);
    }

    public static void DropAnchors(Skeleton3D skeleton)
    {
        StaleAnchors.Clear();
        foreach (var key in Anchors.Keys)
            if (ReferenceEquals(key.Skeleton, skeleton)) StaleAnchors.Add(key);
        foreach (var key in StaleAnchors) Anchors.Remove(key);
        StaleAnchors.Clear();
    }

    public static bool Covers(Node3D node) => Source != null && Source.TryAnchor(node, out _);

    public static bool Rooted(Node3D node) => Covers(node) || LinkOf(node).Parent != null;

    public static Transform3D Global(Node3D node)
    {
        if (Nodes.TryGet(node, out var cached)) return cached;
        Transform3D global;
        if (Source != null && Source.TryAnchor(node, out var anchored)) global = anchored;
        else
        {
            var link = LinkOf(node);
            global = link.Parent != null && GodotObject.IsInstanceValid(link.Parent)
                ? Global(link.Parent) * LocalOf(node, ref link.Watch)
                : node.GlobalTransform;
        }
        Nodes.Store(node, global);
        return global;
    }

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

    private static Transform3D LocalOf(Node3D node, ref FxLocalWatch watch) =>
        watch.ReadsEveryFrame ? watch.Seen(node.Transform) : watch.Local;

    private static Link LinkOf(Node3D node)
    {
        double now = FxClock.Now;
        if (Links.TryGetValue(node, out var link) && now < link.CheckAt) return link;
        bool known = link != null;
        link ??= FreeLinks.TryPop(out var free) ? free : new Link();
        Links[node] = link;
        link.CheckAt = now + LinkRefreshSeconds * (1.0 + GD.Randf());
        var previous = link.Parent;
        link.Parent = null;
        if (node == FxSystem.LocalBody || node.TopLevel) return link;
        var parent = node.GetParentOrNull<Node3D>();
        if (parent == null || !Rooted(parent)) return link;
        link.Parent = parent;
        if (known && ReferenceEquals(previous, parent)) link.Watch.Settle(node.Transform);
        else link.Watch.Start(node.Transform, node is BoneAttachment3D);
        return link;
    }

    private static void Prune()
    {
        Stale.Clear();
        foreach (var node in Links.Keys)
            if (!GodotObject.IsInstanceValid(node)) Stale.Add(node);
        foreach (var node in Stale)
            if (Links.Remove(node, out var link)) Recycle(link);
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
