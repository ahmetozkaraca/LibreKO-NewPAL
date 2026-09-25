using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO.Crowd;

public readonly record struct CrowdGrow(int Bucket, Vector3 Center, float Reach);

public sealed class CrowdAnchors
{
    public const float Drift = CrowdBounds.Pad / 2f;

    private const int Stride = 4;
    private const int ReachAt = 3;
    private const float Unanchored = -1f;

    private float[] _anchors = Array.Empty<float>();
    private List<int>?[] _buckets = Array.Empty<List<int>?>();
    private int[] _joined = Array.Empty<int>();

    public void Join(int slot, int bucket)
    {
        Ensure(slot);
        (_buckets[slot] ??= new List<int>()).Add(bucket);
        _joined[slot]++;
        _anchors[slot * Stride + ReachAt] = Unanchored;
    }

    public void Leave(int slot, int bucket)
    {
        if (slot < _buckets.Length && _buckets[slot] is { } buckets && buckets.Remove(bucket)) _joined[slot]--;
    }

    public void Sweep(ReadOnlySpan<float> entities, int count, List<CrowdGrow> grows)
    {
        int slots = Math.Min(count, _joined.Length);
        for (int slot = 0; slot < slots; slot++)
        {
            if (_joined[slot] == 0) continue;
            int at = slot * Stride;
            if (!CrowdPacking.Shown(entities, slot))
            {
                _anchors[at + ReachAt] = Unanchored;
                continue;
            }
            var pos = CrowdPacking.PositionOf(entities, slot);
            float reach = CrowdPacking.ReachOf(entities, slot);
            if (reach <= _anchors[at + ReachAt]
                && Math.Abs(pos.X - _anchors[at]) <= Drift
                && Math.Abs(pos.Y - _anchors[at + 1]) <= Drift
                && Math.Abs(pos.Z - _anchors[at + 2]) <= Drift) continue;
            _anchors[at] = pos.X;
            _anchors[at + 1] = pos.Y;
            _anchors[at + 2] = pos.Z;
            _anchors[at + ReachAt] = reach;
            foreach (int bucket in _buckets[slot]!) grows.Add(new CrowdGrow(bucket, pos, reach + Drift));
        }
    }

    public void Fit(CrowdMembers members, ref CrowdBounds bounds)
    {
        int count = members.Count;
        for (int i = 0; i < count; i++)
        {
            int at = members.SlotAt(i) * Stride;
            if (at >= _anchors.Length) continue;
            float reach = _anchors[at + ReachAt];
            if (reach < 0f) continue;
            bounds.Add(new Vector3(_anchors[at], _anchors[at + 1], _anchors[at + 2]), reach + Drift);
        }
    }

    private void Ensure(int slot)
    {
        if (slot < _buckets.Length) return;
        int size = Math.Max(slot + 1, _buckets.Length * 2);
        Array.Resize(ref _buckets, size);
        Array.Resize(ref _joined, size);
        int old = _anchors.Length;
        Array.Resize(ref _anchors, size * Stride);
        for (int at = old + ReachAt; at < _anchors.Length; at += Stride) _anchors[at] = Unanchored;
    }
}
