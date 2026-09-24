using System.Collections.Generic;

namespace LibreKO.Domain;

public readonly record struct ClothCandidate(float DistanceSq, bool Eligible, bool Active, bool Priority);

public static class CapeBudget
{
    public const int MaxSimulated = 10;
    public const float Range = 20f;
    public const float RangeHysteresis = 2f;
    public const float ActiveBias = 0.8f;
    public const double PassInterval = 0.2;

    private const float PriorityRank = -1f;

    public static void Choose(IReadOnlyList<ClothCandidate> candidates, bool[] simulate, List<int> ranked)
    {
        ranked.Clear();
        for (int i = 0; i < candidates.Count; i++)
        {
            simulate[i] = false;
            var candidate = candidates[i];
            float range = candidate.Active ? Range + RangeHysteresis : Range;
            if (candidate.Eligible && candidate.DistanceSq <= range * range) ranked.Add(i);
        }
        ranked.Sort((a, b) => Rank(candidates[a]).CompareTo(Rank(candidates[b])));
        for (int k = 0; k < ranked.Count && k < MaxSimulated; k++) simulate[ranked[k]] = true;
    }

    private static float Rank(ClothCandidate candidate) =>
        candidate.Priority ? PriorityRank
        : candidate.Active ? candidate.DistanceSq * ActiveBias
        : candidate.DistanceSq;
}
