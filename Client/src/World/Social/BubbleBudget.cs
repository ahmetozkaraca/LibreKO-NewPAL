namespace LibreKO;

public enum BubbleVerdict { Reject, Add, ReplaceFarthest }

public static class BubbleBudget
{
    public const int MaxBubbles = 24;
    public const float MaxDistance = 45f;

    public static bool Exempt(bool own, byte channel) => own || channel == ChatChannel.Party;

    public static float Rank(bool exempt, float distanceSquared) => exempt ? 0f : distanceSquared;

    public static BubbleVerdict Judge(float distanceSquared, bool exempt, int active, float farthestSquared)
    {
        if (!exempt && distanceSquared > MaxDistance * MaxDistance) return BubbleVerdict.Reject;
        if (active < MaxBubbles) return BubbleVerdict.Add;
        return Rank(exempt, distanceSquared) < farthestSquared ? BubbleVerdict.ReplaceFarthest : BubbleVerdict.Reject;
    }
}
