using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World
{
    private const int BlockerPool = 24;
    private const float BlockerRange = 16f;
    private const double BlockerInterval = 0.1;

    private static readonly Dictionary<float, CapsuleShape3D> BlockerShapes = new();
    private readonly List<(StaticBody3D Body, CollisionShape3D Shape)> _blockers = new();
    private readonly List<Ent?> _blockerEnts = new();
    private readonly List<(float DistanceSq, Ent Ent)> _blockerNear = new();
    private bool _blockersDue = true;
    private double _blockersAt;

    private void BlockerTick(double now, Vector3 selfPos)
    {
        if (_blockersDue || now >= _blockersAt) ChooseBlockers(now, selfPos);
        for (int i = 0; i < _blockerEnts.Count; i++)
            if (_blockerEnts[i] is { } e && _blockers[i].Body.Position != e.Pos) _blockers[i].Body.Position = e.Pos;
    }

    private void ChooseBlockers(double now, Vector3 selfPos)
    {
        _blockersDue = false;
        _blockersAt = now + BlockerInterval;
        _blockerNear.Clear();
        float range2 = BlockerRange * BlockerRange;
        foreach (var e in _ents.Values)
        {
            if (e.Parked || !BlocksMovement(e)) continue;
            float d = e.Pos.DistanceSquaredTo(selfPos);
            if (d <= range2) _blockerNear.Add((d, e));
        }
        _blockerNear.Sort(static (a, b) => a.DistanceSq.CompareTo(b.DistanceSq));
        int count = Math.Min(_blockerNear.Count, BlockerPool);
        for (int i = 0; i < count; i++)
        {
            var e = _blockerNear[i].Ent;
            var (body, shape) = BlockerAt(i);
            float radius = e.IsNpc ? e.Radius : PlayerCapsuleRadius;
            if (!BlockerShapes.TryGetValue(radius, out var capsule))
                BlockerShapes[radius] = capsule = CapsuleShape(radius);
            if (shape.Shape != capsule) shape.Shape = capsule;
            var offset = new Vector3(0, PlayerCapsuleOffsetY - e.Lift, 0);
            if (shape.Position != offset) shape.Position = offset;
            body.Position = e.Pos;
            if (body.CollisionLayer != BlockerCollisionLayer) body.CollisionLayer = BlockerCollisionLayer;
            _blockerEnts[i] = e;
        }
        for (int i = count; i < _blockers.Count; i++)
        {
            _blockerEnts[i] = null;
            if (_blockers[i].Body.CollisionLayer != 0) _blockers[i].Body.CollisionLayer = 0;
        }
    }

    private (StaticBody3D Body, CollisionShape3D Shape) BlockerAt(int index)
    {
        while (_blockers.Count <= index)
        {
            var body = new StaticBody3D { CollisionMask = 0, CollisionLayer = 0 };
            var shape = new CollisionShape3D();
            body.AddChild(shape);
            _entities.AddChild(body);
            _blockers.Add((body, shape));
            _blockerEnts.Add(null);
        }
        return _blockers[index];
    }
}
