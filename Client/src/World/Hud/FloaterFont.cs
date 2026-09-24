using Godot;

namespace LibreKO;

public static class FloaterFont
{
    public const int MinSize = 9;

    private static readonly float[] Buckets = { 1f, 0.82f, 0.66f };

    public static int Bucketed(int baseSize, float uiScale, float nearFactor, out float fit)
    {
        int wanted = Mathf.Max(MinSize, Mathf.RoundToInt(baseSize * uiScale * nearFactor));
        float bucket = Buckets[0];
        foreach (float candidate in Buckets)
            if (candidate >= nearFactor) bucket = candidate;
        int size = Mathf.Max(MinSize, Mathf.RoundToInt(baseSize * uiScale * bucket));
        fit = Mathf.Min(1f, wanted / (float)size);
        return size;
    }
}
