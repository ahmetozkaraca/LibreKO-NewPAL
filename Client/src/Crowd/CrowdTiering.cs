using System.Collections.Generic;

namespace LibreKO.Crowd;

public readonly record struct TierCandidate(float DistanceSq, bool Forced, bool Detailed, bool CrowdCapable, bool Recent = false);

public static class CrowdTiering
{
    public const float KeepBias = 0.5f;
    public const double PassInterval = 0.25;
    public const double MinDwellSeconds = 5.0;
    public const ulong BodySweepFrames = 61;

    private const float SettlingRank = -1f;
    private const float CoolingRank = float.MaxValue;

    public static void Choose(IReadOnlyList<TierCandidate> candidates, int quota, bool[] detailed, List<int> ranked)
    {
        ranked.Clear();
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            detailed[i] = c.Forced || !c.CrowdCapable;
            if (!detailed[i]) ranked.Add(i);
        }
        ranked.Sort((a, b) => Rank(candidates[a]).CompareTo(Rank(candidates[b])));
        for (int k = 0; k < ranked.Count && k < quota; k++) detailed[ranked[k]] = true;
    }

    public static bool BodySweepDue(int id, ulong frame) => ((ulong)(uint)id + frame) % BodySweepFrames == 0;

    private static float Rank(TierCandidate c) =>
        c.Recent ? c.Detailed ? SettlingRank : CoolingRank
        : c.Detailed ? c.DistanceSq * KeepBias
        : c.DistanceSq;
}
