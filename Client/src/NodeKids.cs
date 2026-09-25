using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Godot;

namespace LibreKO;

public static class NodeKids
{
    public static ChildList Kids([NotNull] this Node node) => new(node);

    public static T? FindFirst<T>(this Node node) where T : class
    {
        if (node is T found) return found;
        foreach (var child in node.Kids())
            if (child.FindFirst<T>() is { } nested) return nested;
        return null;
    }

    public static List<T> FindAll<T>(this Node node) where T : class
    {
        var into = new List<T>();
        node.CollectAll(into);
        return into;
    }

    public static void CollectAll<T>(this Node node, List<T> into) where T : class
    {
        if (node is T found) into.Add(found);
        foreach (var child in node.Kids()) child.CollectAll(into);
    }

    public static void ForceDoubleSided(this Node node)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
                if (mi.GetActiveMaterial(i) is BaseMaterial3D bm && bm.CullMode != BaseMaterial3D.CullModeEnum.Disabled)
                    bm.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        foreach (var child in node.Kids()) child.ForceDoubleSided();
    }

    public readonly struct ChildList
    {
        private readonly Node _node;

        public ChildList(Node node) => _node = node;

        public ChildEnumerator GetEnumerator() => new(_node);
    }

    public struct ChildEnumerator : IDisposable
    {
        private Node[]? _items;
        private readonly int _count;
        private int _index;

        public ChildEnumerator(Node node)
        {
            _count = node.GetChildCount();
            _items = _count == 0 ? null : ArrayPool<Node>.Shared.Rent(_count);
            for (int i = 0; i < _count; i++) _items![i] = node.GetChild(i);
            _index = -1;
        }

        public readonly Node Current => _items![_index];

        public bool MoveNext() => ++_index < _count;

        public void Dispose()
        {
            if (_items == null) return;
            Array.Clear(_items, 0, _count);
            ArrayPool<Node>.Shared.Return(_items);
            _items = null;
        }
    }
}
