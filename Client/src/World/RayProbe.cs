using Godot;

namespace LibreKO;

public sealed partial class RayProbe : RayCast3D
{
    public static RayProbe Attach(Node parent, uint mask, CollisionObject3D? exclude)
    {
        var probe = new RayProbe { TopLevel = true, Enabled = false, CollisionMask = mask };
        if (exclude != null) probe.AddException(exclude);
        parent.AddChild(probe);
        return probe;
    }

    public bool Cast(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal)
    {
        GlobalPosition = from;
        TargetPosition = to - from;
        ForceRaycastUpdate();
        if (!IsColliding())
        {
            point = default;
            normal = default;
            return false;
        }
        point = GetCollisionPoint();
        normal = GetCollisionNormal();
        return true;
    }
}
