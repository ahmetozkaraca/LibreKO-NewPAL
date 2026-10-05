using Godot;
using Xunit;

namespace LibreKO.Tests;

public class EntityPickerTests
{
    private static readonly Vector2 Viewport = new(1920f, 1080f);
    private const float Near = 0.05f;
    private const float Far = 4000f;
    private const float Fov = 70f;
    private const float PickRadius = 48f;
    private const float PadPx = 3f;
    private const float MinPx = 14f;
    private const float BoxDist = 40f;

    private static ScreenProjector View(Vector3 eye, Vector3 target)
    {
        var camera = Transform3D.Identity.LookingAt(target - eye, Vector3.Up);
        camera.Origin = eye;
        var projection = Projection.CreatePerspective(Fov, Viewport.X / Viewport.Y, Near, Far, false);
        return new ScreenProjector(camera, camera, projection, Viewport, Near);
    }

    private static float BoundOf(Aabb box) => box.GetCenter().Length() + box.Size.Length() * 0.5f;

    private static PickHit Reference(in ScreenProjector view, Vector2 mouse, float radius,
        IReadOnlyList<PickBody> bodies, Func<int, Aabb> localBox)
    {
        int bestId = -1, boxedId = -1;
        float pixels = radius, boxedDepth = float.MaxValue;
        foreach (var body in bodies)
        {
            var head = body.Xform.Origin + Vector3.Up;
            if (view.IsBehind(head)) continue;
            if (view.Eye.DistanceSquaredTo(head) <= BoxDist * BoxDist
                && EntityPicker.BodyRect(view, body.Xform, localBox(body.Id), PadPx, MinPx) is { } rect
                && rect.HasPoint(mouse))
            {
                float depth = view.Eye.DistanceSquaredTo(body.Xform.Origin);
                if (depth < boxedDepth) { boxedDepth = depth; boxedId = body.Id; }
            }
            float d = view.Project(head).DistanceTo(mouse);
            if (d < pixels) { pixels = d; bestId = body.Id; }
        }
        return boxedId >= 0 ? new PickHit(boxedId, 0f) : new PickHit(bestId, pixels);
    }

    [Fact]
    public void TheLookTargetProjectsToTheScreenCentre()
    {
        var view = View(new Vector3(0, 5, 10), Vector3.Zero);

        var centre = view.Project(Vector3.Zero);

        Assert.Equal(Viewport.X / 2f, centre.X, 2);
        Assert.Equal(Viewport.Y / 2f, centre.Y, 2);
        Assert.True(view.Project(new Vector3(3, 0, 0)).X > centre.X);
        Assert.True(view.Project(new Vector3(0, 3, 0)).Y < centre.Y);
    }

    [Fact]
    public void PointsBehindTheCameraAreBehind()
    {
        var view = View(new Vector3(0, 5, 10), Vector3.Zero);

        Assert.True(view.IsBehind(new Vector3(0, 5, 20)));
        Assert.False(view.IsBehind(Vector3.Zero));
    }

    [Fact]
    public void ALargeBodyCoversTheMouseFarFromItsCentre()
    {
        var view = View(new Vector3(0, 2, 12), new Vector3(0, 2, 0));
        var boxes = new Dictionary<int, Aabb>
        {
            [1] = new Aabb(new Vector3(-6, 0, -6), new Vector3(12, 10, 12)),
            [2] = new Aabb(new Vector3(-0.3f, 0, -0.3f), new Vector3(0.6f, 1.8f, 0.6f)),
        };
        var bodies = new List<PickBody>
        {
            new(1, Vector3.Zero, 0f, BoundOf(boxes[1])),
            new(2, new Vector3(0.5f, 0, 8f), 0f, BoundOf(boxes[2])),
        };
        var mouse = view.Project(new Vector3(5f, 8f, 0f));

        var hit = new EntityPicker().Pick(view, mouse, PickRadius, bodies, id => boxes[id], PadPx, MinPx, BoxDist);

        Assert.Equal(new PickHit(1, 0f), hit);
    }

    [Fact]
    public void ABodyBeyondTheBoxDistanceIsPickedByItsCentreOnly()
    {
        var view = View(new Vector3(0, 2, 60), new Vector3(0, 2, 0));
        var box = new Aabb(new Vector3(-6, 0, -6), new Vector3(12, 10, 12));
        var bodies = new List<PickBody> { new(1, Vector3.Zero, 0f, BoundOf(box)) };
        var mouse = view.Project(new Vector3(5f, 8f, 0f));

        var hit = new EntityPicker().Pick(view, mouse, PickRadius, bodies, _ => box, PadPx, MinPx, BoxDist);

        Assert.NotEqual(new PickHit(1, 0f), hit);
    }

    [Fact]
    public void TheNearestCentreWinsWhenNoBodyIsUnderTheMouse()
    {
        var view = View(new Vector3(0, 2, 12), new Vector3(0, 2, 0));
        var small = new Aabb(new Vector3(-0.1f, 0, -0.1f), new Vector3(0.2f, 0.2f, 0.2f));
        var bodies = new List<PickBody>
        {
            new(1, new Vector3(-2, 0, 0), 0f, BoundOf(small)),
            new(2, new Vector3(2, 0, 0), 0f, BoundOf(small)),
        };
        var mouse = view.Project(new Vector3(1.6f, 1f, 0f));

        var hit = new EntityPicker().Pick(view, mouse, PickRadius, bodies, _ => small, PadPx, MinPx, BoxDist);

        Assert.Equal(2, hit.Id);
        Assert.True(hit.Pixels > 0f);
    }

    [Fact]
    public void ThePreFilterNeverChangesTheResult()
    {
        var random = new Random(4242);
        for (int scene = 0; scene < 200; scene++)
        {
            var eye = new Vector3(random.NextSingle() * 40 - 20, 2 + random.NextSingle() * 30, random.NextSingle() * 40 - 20);
            var view = View(eye, new Vector3(random.NextSingle() * 10 - 5, 0, random.NextSingle() * 10 - 5));
            var bodies = new List<PickBody>();
            var boxes = new Dictionary<int, Aabb>();
            for (int id = 0; id < 40; id++)
            {
                var origin = new Vector3(random.NextSingle() * 80 - 40, random.NextSingle() * 4, random.NextSingle() * 80 - 40);
                var size = new Vector3(0.2f + random.NextSingle() * 6f, 0.2f + random.NextSingle() * 8f, 0.2f + random.NextSingle() * 6f);
                boxes[id] = new Aabb(new Vector3(-size.X / 2, random.NextSingle() * 0.5f, -size.Z / 2), size);
                bodies.Add(new PickBody(id, origin, random.NextSingle() * 360f, BoundOf(boxes[id])));
            }
            for (int probe = 0; probe < 30; probe++)
            {
                var anchor = bodies[random.Next(bodies.Count)].Origin + Vector3.Up;
                var mouse = view.IsBehind(anchor)
                    ? new Vector2(random.NextSingle() * Viewport.X, random.NextSingle() * Viewport.Y)
                    : view.Project(anchor) + new Vector2(random.NextSingle() * 400 - 200, random.NextSingle() * 400 - 200);

                var expected = Reference(view, mouse, PickRadius, bodies, id => boxes[id]);
                var actual = new EntityPicker().Pick(view, mouse, PickRadius, bodies, id => boxes[id], PadPx, MinPx, BoxDist);

                Assert.Equal(expected, actual);
            }
        }
    }

    [Fact]
    public void ABodyAwayFromTheMouseNeverAsksForItsBox()
    {
        var view = View(new Vector3(0, 2, 12), new Vector3(0, 2, 0));
        var box = new Aabb(new Vector3(-0.3f, 0, -0.3f), new Vector3(0.6f, 1.8f, 0.6f));
        var bodies = new List<PickBody>
        {
            new(1, new Vector3(-6, 0, 0), 0f, BoundOf(box)),
            new(2, new Vector3(6, 0, 0), 0f, BoundOf(box)),
        };
        var asked = new List<int>();
        var mouse = view.Project(new Vector3(6f, 1f, 0f));

        var hit = new EntityPicker().Pick(view, mouse, PickRadius, bodies, id => { asked.Add(id); return box; }, PadPx, MinPx, BoxDist);

        Assert.Equal(new PickHit(2, 0f), hit);
        Assert.Equal(new[] { 2 }, asked);
    }

    [Fact]
    public void TheBodyTransformFollowsPositionAndYaw()
    {
        var body = new PickBody(1, new Vector3(3, 1, -2), 90f, 1f);

        var corner = body.Xform * new Vector3(1, 0, 0);

        Assert.Equal(3f, corner.X, 4);
        Assert.Equal(-3f, corner.Z, 4);
    }

    [Fact]
    public void OnlyTheNearestCoveringBodyIsMeasured()
    {
        var view = View(new Vector3(0, 2, 12), new Vector3(0, 2, 0));
        var box = new Aabb(new Vector3(-0.3f, 0, -0.3f), new Vector3(0.6f, 1.8f, 0.6f));
        var bodies = new List<PickBody>
        {
            new(1, new Vector3(0, 0, -4), 0f, BoundOf(box)),
            new(2, new Vector3(0, 0, 4), 0f, BoundOf(box)),
            new(3, new Vector3(0, 0, 0), 0f, BoundOf(box)),
        };
        var asked = new List<int>();
        var mouse = view.Project(new Vector3(0f, 1f, 4f));

        var hit = new EntityPicker().Pick(view, mouse, PickRadius, bodies, id => { asked.Add(id); return box; }, PadPx, MinPx, BoxDist);

        Assert.Equal(new PickHit(2, 0f), hit);
        Assert.Equal(new[] { 2 }, asked);
    }
}
