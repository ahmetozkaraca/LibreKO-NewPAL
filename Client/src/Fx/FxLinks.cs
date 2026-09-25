using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public interface IFxLinkNodes<TNode> where TNode : class
{
    double Now { get; }

    double RefreshAfter();

    bool Valid(TNode node);

    bool TryAnchor(TNode node, out Transform3D world);

    TNode? LinkParent(TNode node);

    bool Moves(TNode node);

    Transform3D Local(TNode node);

    Transform3D World(TNode node);
}

public sealed class FxLinks<TNode> where TNode : class
{
    private sealed class Link
    {
        public TNode? Parent;
        public FxLocalWatch Watch;
        public double CheckAt;
        public int Stamp = FxFrameStamp.Never;
        public Transform3D World;
        public TNode? Base;
        public Transform3D Offset;
        public double Until;
        public int Shape = FxFrameStamp.Never;
    }

    private readonly IFxLinkNodes<TNode> _nodes;
    private readonly FxFrameStamp _frame = new();
    private readonly Dictionary<TNode, Link> _links = new(ReferenceEqualityComparer.Instance);
    private readonly Stack<Link> _free = new();
    private readonly List<TNode> _stale = new();
    private int _shape;

    public FxLinks(IFxLinkNodes<TNode> nodes) => _nodes = nodes;

    public int Count => _links.Count;

    public void BeginFrame() => _frame.Begin();

    public void EndFrame() => _frame.End();

    public bool Rooted(TNode node) => _nodes.TryAnchor(node, out _) || LinkOf(node).Parent != null;

    public Transform3D Global(TNode node)
    {
        _links.TryGetValue(node, out var link);
        if (link != null && _frame.Fresh(link.Stamp)) return link.World;
        if (_nodes.TryAnchor(node, out var anchored)) return anchored;
        link = LinkOf(node, link);
        Transform3D world;
        if (link.Parent == null || !_nodes.Valid(link.Parent)) world = _nodes.World(node);
        else if (link.Watch.ReadsEveryFrame) world = Global(link.Parent) * link.Watch.Seen(_nodes.Local(node));
        else
        {
            Fold(link);
            world = Global(link.Base!) * link.Offset;
        }
        link.World = world;
        link.Stamp = _frame.Stamp;
        return world;
    }

    public void Forget(TNode moved)
    {
        Changed();
        if (_links.Remove(moved, out var link)) Recycle(link);
    }

    public void ForgetAll()
    {
        Changed();
        foreach (var link in _links.Values) Recycle(link);
        _links.Clear();
    }

    public void Prune()
    {
        _stale.Clear();
        foreach (var node in _links.Keys)
            if (!_nodes.Valid(node)) _stale.Add(node);
        foreach (var node in _stale) Forget(node);
        _stale.Clear();
    }

    private void Changed()
    {
        _frame.Invalidate();
        _shape++;
    }

    private void Recycle(Link link)
    {
        link.Parent = null;
        link.Base = null;
        link.Watch = default;
        link.Stamp = FxFrameStamp.Never;
        link.Shape = FxFrameStamp.Never;
        _free.Push(link);
    }

    private void Fold(Link link)
    {
        if (link.Shape == _shape && _nodes.Now < link.Until && _nodes.Valid(link.Base!)) return;
        var parent = link.Parent!;
        link.Shape = _shape;
        link.Base = parent;
        link.Offset = link.Watch.Local;
        link.Until = link.CheckAt;
        if (_nodes.TryAnchor(parent, out _)) return;
        var up = LinkOf(parent);
        if (up.Parent == null || !_nodes.Valid(up.Parent) || up.Watch.ReadsEveryFrame)
        {
            link.Until = Math.Min(link.Until, up.CheckAt);
            return;
        }
        Fold(up);
        link.Base = up.Base;
        link.Offset = up.Offset * link.Watch.Local;
        link.Until = Math.Min(link.Until, up.Until);
    }

    private Link LinkOf(TNode node)
    {
        _links.TryGetValue(node, out var link);
        return LinkOf(node, link);
    }

    private Link LinkOf(TNode node, Link? link)
    {
        double now = _nodes.Now;
        if (link != null && now < link.CheckAt) return link;
        bool known = link != null;
        if (link == null)
        {
            link = _free.TryPop(out var free) ? free : new Link();
            _links[node] = link;
        }
        link.CheckAt = now + _nodes.RefreshAfter();
        var previous = link.Parent;
        link.Parent = null;
        var parent = _nodes.LinkParent(node);
        if (parent == null || !Rooted(parent)) return link;
        link.Parent = parent;
        var local = _nodes.Local(node);
        if (known && ReferenceEquals(previous, parent)) link.Watch.Settle(local);
        else link.Watch.Start(local, _nodes.Moves(node));
        return link;
    }
}
