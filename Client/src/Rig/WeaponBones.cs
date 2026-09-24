﻿using Godot;
using LibreKO.Domain;

namespace LibreKO;

public static class WeaponBones
{
    private const string RightWrist = "rightwrist";
    private const string LeftWrist = "leftwrist";
    private const string LeftForearm = "leftelbow";

    public static int For(Skeleton3D skel, bool right, int itemId)
    {
        if (!right && ItemData.Get(itemId)?.Kind == ItemData.Kind.Shield)
            return Find(skel, LeftForearm);

        int wrist = Find(skel, right ? RightWrist : LeftWrist);
        if (wrist < 0) return -1;
        var kids = skel.GetBoneChildren(wrist);
        return kids.Length > 0 ? kids[0] : wrist;
    }

    private static int Find(Skeleton3D skel, string key)
    {
        for (int i = 0; i < skel.GetBoneCount(); i++)
            if (skel.GetBoneName(i).Replace(" ", "").ToLower() == key) return i;
        return -1;
    }
}
