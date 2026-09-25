using Godot;

namespace LibreKO;

public partial class World
{
    private static bool TryCrowdBoneLocal(Ent ent, int bone, out Vector3 local)
    {
        local = Vector3.Zero;
        if (!InCrowd(ent) || ent.CrowdModel!.Baked is not { } baked) return false;
        if (bone < 0 || bone >= baked.BoneCount || ent.CrowdFrame < 0 || ent.CrowdFrame >= baked.FrameCount) return false;
        var pose = ent.CrowdModel.SkeletonBase * baked.BoneGlobal(ent.CrowdFrame, bone);
        local = pose.Origin * ent.Scale;
        return true;
    }
}
