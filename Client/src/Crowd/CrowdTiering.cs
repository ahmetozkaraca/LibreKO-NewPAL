using System.Collections.Generic;
using LibreKO.Domain;

namespace LibreKO.Crowd;

public enum TierClaim
{
    None,
    Pinned,
    Attacker,
}

public readonly record struct TierCandidate(float DistanceSq, TierClaim Claim, bool Detailed, bool Recent = false);

public static class CrowdTiering
{
    public const float KeepBias = 0.5f;
    public const double PassInterval = 0.25;
    public const double MinDwellSeconds = 5.0;
    public const ulong BodySweepFrames = 61;
    public const int MaxAttackers = 8;

    private const float SettlingRank = -1f;
    private const float CoolingRank = float.MaxValue;

    public static void Choose(IReadOnlyList<TierCandidate> candidates, int quota, bool[] detailed, TopK attackers, TopK rest)
    {
        attackers.Reset(candidates.Count);
        rest.Reset(candidates.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            detailed[i] = c.Claim == TierClaim.Pinned;
            if (c.Claim == TierClaim.Attacker) attackers.Offer(i, c.DistanceSq);
        }
        attackers.Select(MaxAttackers, detailed);
        for (int i = 0; i < candidates.Count; i++)
            if (!detailed[i]) rest.Offer(i, Rank(candidates[i]));
        rest.Select(quota, detailed);
    }

    public static bool BodySweepDue(int id, ulong frame) => ((ulong)(uint)id + frame) % BodySweepFrames == 0;

    private static float Rank(TierCandidate c) =>
        c.Recent ? c.Detailed ? SettlingRank : CoolingRank
        : c.Detailed ? c.DistanceSq * KeepBias
        : c.DistanceSq;
}
