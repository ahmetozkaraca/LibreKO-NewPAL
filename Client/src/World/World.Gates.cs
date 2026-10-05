using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World
{
    private const int ObjectEventGate = 1;
    private const float GateMatchRadius = 4f;

    private sealed class GateCollider
    {
        public Vector2 KoXZ;
        public StaticBody3D Body = null!;
    }

    private readonly List<GateCollider> _gateColliders = new();
    private readonly List<(Vector2 KoXZ, bool Open)> _gateStates = new();

    private void AddGateColliders()
    {
        foreach (var o in _objects) AddGateCollider(o);
    }

    private void AddGateCollider(ObjInfo o)
    {
        if (o.EventType != ObjectEventGate || _scenery == null || o.HitMesh is not { } mesh) return;
        var xform = o.HitXform;
        var source = mesh.GetFaces();
        if (source.Length == 0) return;
        var faces = new Vector3[source.Length];
        for (int i = 0; i < source.Length; i++) faces[i] = xform * source[i];

        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces);
        var body = new StaticBody3D { Name = $"Gate{o.EventId}", CollisionLayer = 0, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = shape });
        _scenery.AddChild(body);

        var gate = new GateCollider { KoXZ = new Vector2(o.KoPos.X, o.KoPos.Z), Body = body };
        _gateColliders.Add(gate);
        foreach (var (at, open) in _gateStates)
            if (at.DistanceTo(gate.KoXZ) <= GateMatchRadius) SetGateClosed(gate, !open);
    }

    private void NoteGateState(float koX, float koZ, bool open)
    {
        var at = new Vector2(koX, koZ);
        _gateStates.RemoveAll(s => s.KoXZ.DistanceTo(at) <= GateMatchRadius);
        _gateStates.Add((at, open));
        foreach (var gate in _gateColliders)
            if (gate.KoXZ.DistanceTo(at) <= GateMatchRadius) SetGateClosed(gate, !open);
    }

    private static void SetGateClosed(GateCollider gate, bool closed)
    {
        if (GodotObject.IsInstanceValid(gate.Body))
            gate.Body.CollisionLayer = closed ? WorldCollisionLayer : 0u;
    }
}
