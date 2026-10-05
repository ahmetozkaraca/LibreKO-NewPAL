using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public enum WeaponHand
{
    Right,
    Left,
    Shield,
}

public static class WeaponBones
{
    private const string RightWrist = "rightwrist";
    private const string LeftWrist = "leftwrist";
    private const string LeftForearm = "leftelbow";
    private const int Hands = 3;
    public const int NoBone = -1;

    private static readonly ConditionalWeakTable<Skeleton3D, int[]> BySkeleton = new();

    public static WeaponHand HandOf(bool right, int itemId) =>
        right ? WeaponHand.Right
        : ItemData.Get(itemId)?.Kind == ItemData.Kind.Shield ? WeaponHand.Shield
        : WeaponHand.Left;

    public static int For(Skeleton3D skel, WeaponHand hand)
    {
        if (!BySkeleton.TryGetValue(skel, out var bones))
        {
            int count = skel.GetBoneCount();
            var names = new string[count];
            var parents = new int[count];
            for (int i = 0; i < count; i++)
            {
                names[i] = skel.GetBoneName(i);
                parents[i] = skel.GetBoneParent(i);
            }
            bones = Table(names, parents);
            BySkeleton.AddOrUpdate(skel, bones);
        }
        return bones[(int)hand];
    }

    public static int[] Table(IReadOnlyList<string> names, IReadOnlyList<int> parents)
    {
        var bones = new int[Hands];
        for (int hand = 0; hand < Hands; hand++) bones[hand] = For(names, parents, (WeaponHand)hand);
        return bones;
    }

    public static int For(IReadOnlyList<string> names, IReadOnlyList<int> parents, WeaponHand hand)
    {
        if (hand == WeaponHand.Shield && Find(names, LeftForearm) is var forearm && forearm != NoBone) return forearm;

        int wrist = Find(names, hand == WeaponHand.Right ? RightWrist : LeftWrist);
        if (wrist < 0) return NoBone;
        for (int i = 0; i < parents.Count; i++)
            if (parents[i] == wrist) return i;
        return wrist;
    }

    private static int Find(IReadOnlyList<string> names, string key)
    {
        for (int i = 0; i < names.Count; i++)
            if (SameBone(names[i], key)) return i;
        return NoBone;
    }

    public static bool SameBone(string name, string key)
    {
        int k = 0;
        foreach (char c in name)
        {
            if (c == ' ') continue;
            if (k >= key.Length || char.ToLowerInvariant(c) != key[k]) return false;
            k++;
        }
        return k == key.Length;
    }
}
