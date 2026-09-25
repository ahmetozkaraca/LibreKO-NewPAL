using Godot;

namespace LibreKO;

public partial class World
{
    private bool TryEntityBoneGlobal(Ent ent, string bone, out Transform3D xform)
    {
        if (TryCrowdBoneGlobal(ent, bone, out xform)) return true;
        xform = new Transform3D(Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(ent.Yaw), 0f)), ent.Pos);
        if (ent.Skeleton is not { } skeleton || !GodotObject.IsInstanceValid(skeleton)) return false;
        int index = skeleton.FindBone(bone);
        if (index < 0) return false;
        xform = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(index);
        return true;
    }
}
