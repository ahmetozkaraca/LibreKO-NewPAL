using System.Collections.Generic;

namespace LibreKO.Domain;

public readonly record struct ClothCandidate(float DistanceSq, bool Eligible, bool Active, bool Priority);

public static class CapeBudget
{
    public const float Range = 20f;
    public const float RangeHysteresis = 2f;
    public const float ActiveBias = 0.8f;
    public const double PassInterval = 0.2;

    private const float PriorityRank = -1f;

    public static void Choose(IReadOnlyList<ClothCandidate> candidates, int quota, bool[] simulate, TopK ranked)
    {
        ranked.Reset(candidates.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            simulate[i] = false;
            var candidate = candidates[i];
            float range = candidate.Active ? Range + RangeHysteresis : Range;
            if (candidate.Eligible && candidate.DistanceSq <= range * range) ranked.Offer(i, Rank(candidate));
        }
        ranked.Select(quota, simulate);
    }

    private static float Rank(ClothCandidate candidate) =>
        candidate.Priority ? PriorityRank
        : candidate.Active ? candidate.DistanceSq * ActiveBias
        : candidate.DistanceSq;
}
