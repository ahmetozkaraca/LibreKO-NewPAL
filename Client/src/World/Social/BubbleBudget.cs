namespace LibreKO;

public enum BubbleVerdict { Reject, Add, ReplaceFarthest }

public static class BubbleBudget
{
    public const int MaxBubbles = 24;
    public const float MaxDistance = 45f;

    public static BubbleVerdict Judge(float distanceSquared, int active, float farthestSquared,
        int cap = MaxBubbles, float maxDistance = MaxDistance)
    {
        if (distanceSquared > maxDistance * maxDistance) return BubbleVerdict.Reject;
        if (active < cap) return BubbleVerdict.Add;
        return distanceSquared < farthestSquared ? BubbleVerdict.ReplaceFarthest : BubbleVerdict.Reject;
    }
}
