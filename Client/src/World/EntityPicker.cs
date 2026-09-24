using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public readonly record struct PickBody(int Id, Transform3D Xform);

public readonly record struct PickHit(int Id, float Pixels);

public static class EntityPicker
{
    private const int BoxCorners = 8;
    private const float ProjectionSlackPx = 1f;

    public static PickHit Pick(in ScreenProjector view, Vector2 mouse, float radius,
        IReadOnlyList<PickBody> bodies, Func<int, Aabb> localBox, float padPx, float minPx)
    {
        int bestId = -1;
        float pixels = radius;
        int boxedId = -1;
        float boxedDepth = float.MaxValue;
        float margin = Mathf.Max(padPx, minPx * 0.5f) + ProjectionSlackPx;
        foreach (var body in bodies)
        {
            var head = body.Xform.Origin + Vector3.Up;
            if (view.IsBehind(head)) continue;

            if (Covers(view, body.Xform, localBox(body.Id), mouse, padPx, minPx, margin))
            {
                float depth = view.Eye.DistanceSquaredTo(body.Xform.Origin);
                if (depth < boxedDepth) { boxedDepth = depth; boxedId = body.Id; }
            }

            float d = view.Project(head).DistanceTo(mouse);
            if (d < pixels) { pixels = d; bestId = body.Id; }
        }
        return boxedId >= 0 ? new PickHit(boxedId, 0f) : new PickHit(bestId, pixels);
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

    private static bool Covers(in ScreenProjector view, Transform3D xform, Aabb box, Vector2 mouse,
        float padPx, float minPx, float margin)
    {
        var half = box.Size.Abs() * 0.5f;
        float radius = xform.Basis.X.Length() * half.X
                     + xform.Basis.Y.Length() * half.Y
                     + xform.Basis.Z.Length() * half.Z;
        if (!view.MayCover(xform * (box.Position + box.Size * 0.5f), radius, mouse, margin)) return false;
        return BodyRect(view, xform, box, padPx, minPx) is { } rect && rect.HasPoint(mouse);
    }
}
