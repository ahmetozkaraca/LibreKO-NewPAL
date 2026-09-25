using System.Collections.Generic;
using Godot;

namespace LibreKO;

public static class FxRegistry
{
    public sealed class Entry
    {
        public Node3D Node = null!;
        public string Name = "";
        public string Kind = "";
        public Aabb? LocalBounds;
        internal int Index;
    }

    private static readonly List<Entry> _live = new();
    private static readonly Dictionary<Node3D, Entry> _byNode = new(ReferenceEqualityComparer.Instance);

    public static int Count => _live.Count;

    public static T? Track<T>(T? node, string name, string kind, Aabb? localBounds = null) where T : Node3D
    {
        if (node == null) return null;
        if (_byNode.TryGetValue(node, out var known))
        {
            known.Name = name;
            known.Kind = kind;
            known.LocalBounds = localBounds;
            return node;
        }
        var entry = new Entry { Node = node, Name = name, Kind = kind, LocalBounds = localBounds, Index = _live.Count };
        _live.Add(entry);
        _byNode[node] = entry;
        return node;
    }

    public static void Untrack(Node3D node)
    {
        if (!_byNode.Remove(node, out var entry)) return;
        var last = _live[^1];
        _live[entry.Index] = last;
        last.Index = entry.Index;
        _live.RemoveAt(_live.Count - 1);
    }

    public static void Prune()
    {
        for (int i = _live.Count - 1; i >= 0; i--)
            if (!GodotObject.IsInstanceValid(_live[i].Node)) Untrack(_live[i].Node);
    }

    public static void Clear()
    {
        _live.Clear();
        _byNode.Clear();
    }

    public static List<Entry> Live
    {
        get
        {
            Prune();
            foreach (var entry in _live)
                if (entry.Node is FxInstance fx) fx.SyncNodeTransform();
            return _live;
        }
    }
}
