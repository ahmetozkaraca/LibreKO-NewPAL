using System.Collections.Generic;
using Godot;

namespace LibreKO;

public static class MapFxRules
{
    public const float AlwaysRadius = 6f;
    public const float SleepExtra = 30f;
    public const float FrustumMargin = 40f;
    public const float FrustumSleepMargin = 70f;
    public const float SunShaftMinShine = 0.02f;

    public readonly record struct Ranges(float Near2, float Far2, float SleepFar2)
    {
        public static Ranges For(float cullDistance)
        {
            float sleep = cullDistance + SleepExtra;
            return new Ranges(AlwaysRadius * AlwaysRadius, cullDistance * cullDistance, sleep * sleep);
        }
    }

    public static float Margin(bool awake) => awake ? FrustumSleepMargin : FrustumMargin;

    public static bool Show(in Ranges ranges, float distance2, bool inFrustum, bool awake, bool ambientOn, bool picked)
    {
        if (!ambientOn) return false;
        if (picked) return true;
        float far = awake ? ranges.SleepFar2 : ranges.Far2;
        return distance2 <= far && (distance2 <= ranges.Near2 || inFrustum);
    }

    public static bool ShaftsVisible(float shine) => shine > SunShaftMinShine;

    public sealed class NearestFirst : IComparer<(float D2, int Index)>
    {
        public static readonly NearestFirst Instance = new();

        public int Compare((float D2, int Index) a, (float D2, int Index) b) => a.D2.CompareTo(b.D2);
    }
}
