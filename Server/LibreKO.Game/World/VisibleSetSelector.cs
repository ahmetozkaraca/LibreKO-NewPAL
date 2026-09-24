namespace LibreKO.Game.World;

public readonly record struct VisibleCandidate(int CharacterId, float DistanceSquared, bool Always);

public static class VisibleSetSelector
{
    public static HashSet<int> Select(
        IReadOnlyCollection<VisibleCandidate> candidates, IReadOnlySet<int> shown, int cap, float hysteresis)
    {
        if (candidates.Count <= cap)
            return [.. candidates.Select(candidate => candidate.CharacterId)];

        var chosen = candidates
            .Where(candidate => candidate.Always)
            .Select(candidate => candidate.CharacterId)
            .ToHashSet();

        var keepBonus = hysteresis * hysteresis;
        var ranked = candidates
            .Where(candidate => !candidate.Always)
            .OrderBy(candidate => shown.Contains(candidate.CharacterId)
                ? candidate.DistanceSquared / keepBonus
                : candidate.DistanceSquared)
            .ThenBy(candidate => candidate.CharacterId)
            .Take(Math.Max(0, cap - chosen.Count));

        foreach (var candidate in ranked)
            chosen.Add(candidate.CharacterId);

        return chosen;
    }
}
