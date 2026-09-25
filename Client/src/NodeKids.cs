using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using Godot;

namespace LibreKO;

public static class NodeKids
{
    public static ChildList Kids([NotNull] this Node node) => new(node);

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
