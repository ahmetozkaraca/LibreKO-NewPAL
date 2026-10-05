using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public readonly record struct PickBody(int Id, Vector3 Origin, float YawDegrees, float BoundRadius)
{
    public Transform3D Xform => new(Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(YawDegrees), 0f)), Origin);

    public Vector3 ReachCentre => Origin + Vector3.Up * BoundRadius;

    public float Reach => BoundRadius * 2f;
}

public readonly record struct PickHit(int Id, float Pixels);

public sealed class EntityPicker
{
    private const int BoxCorners = 8;
    private const float ProjectionSlackPx = 1f;

    private readonly record struct Candidate(float Depth, int Index);

    private static readonly Comparison<Candidate> NearestFirst = (a, b) =>
        a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth) : a.Index.CompareTo(b.Index);

    private readonly List<Candidate> _candidates = new();

    public PickHit Pick(in ScreenProjector view, Vector2 mouse, float radius,
        IReadOnlyList<PickBody> bodies, Func<int, Aabb> localBox, float padPx, float minPx, float boxDistance)
    {
        int bestId = -1;
        float pixels = radius;
        float margin = Mathf.Max(padPx, minPx * 0.5f) + ProjectionSlackPx;
        float boxDistanceSq = boxDistance * boxDistance;
        _candidates.Clear();
        for (int i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            var head = body.Origin + Vector3.Up;
            if (view.IsBehind(head)) continue;

            float d = view.Project(head).DistanceTo(mouse);
            if (d < pixels) { pixels = d; bestId = body.Id; }

            if (view.Eye.DistanceSquaredTo(head) <= boxDistanceSq && view.MayCover(body.ReachCentre, body.Reach, mouse, margin))
                _candidates.Add(new Candidate(view.Eye.DistanceSquaredTo(body.Origin), i));
        }
        _candidates.Sort(NearestFirst);
        foreach (var candidate in _candidates)
        {
            var body = bodies[candidate.Index];
            if (BodyRect(view, body.Xform, localBox(body.Id), padPx, minPx) is { } rect && rect.HasPoint(mouse))
                return new PickHit(body.Id, 0f);
        }
        return new PickHit(bestId, pixels);
    }

    public static Rect2? BodyRect(in ScreenProjector view, Transform3D xform, Aabb box, float padPx, float minPx)
    {
        var lo = new Vector2(float.MaxValue, float.MaxValue);
        var hi = new Vector2(float.MinValue, float.MinValue);
        for (int c = 0; c < BoxCorners; c++)
        {
            var corner = xform * (box.Position + new Vector3(
                (c & 1) != 0 ? box.Size.X : 0f,
                (c & 2) != 0 ? box.Size.Y : 0f,
                (c & 4) != 0 ? box.Size.Z : 0f));
            if (view.IsBehind(corner)) return null;
            var p = view.Project(corner);
            lo = new Vector2(Mathf.Min(lo.X, p.X), Mathf.Min(lo.Y, p.Y));
            hi = new Vector2(Mathf.Max(hi.X, p.X), Mathf.Max(hi.Y, p.Y));
        }
        var size = hi - lo;
        float gx = Mathf.Max(padPx, (minPx - size.X) * 0.5f);
        float gy = Mathf.Max(padPx, (minPx - size.Y) * 0.5f);
        return new Rect2(lo - new Vector2(gx, gy), size + new Vector2(gx, gy) * 2f);
    }
}
