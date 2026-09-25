using System.Collections.Generic;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public static class WeaponBones
{
    private const string RightWrist = "rightwrist";
    private const string LeftWrist = "leftwrist";
    private const string LeftForearm = "leftelbow";

    public static int For(Skeleton3D skel, bool right, int itemId)
    {
        int count = skel.GetBoneCount();
        var names = new string[count];
        var parents = new int[count];
        for (int i = 0; i < count; i++)
        {
            names[i] = skel.GetBoneName(i);
            parents[i] = skel.GetBoneParent(i);
        }
        return For(names, parents, right, itemId);
    }

    public static int For(IReadOnlyList<string> names, IReadOnlyList<int> parents, bool right, int itemId)
    {
        if (!right && ItemData.Get(itemId)?.Kind == ItemData.Kind.Shield)
            return Find(names, LeftForearm);

        int wrist = Find(names, right ? RightWrist : LeftWrist);
        if (wrist < 0) return -1;
        for (int i = 0; i < parents.Count; i++)
            if (parents[i] == wrist) return i;
        return wrist;
    }

    private static int Find(IReadOnlyList<string> names, string key)
    {
        for (int i = 0; i < names.Count; i++)
            if (names[i].Replace(" ", "").ToLower() == key) return i;
        return -1;
    }
}
