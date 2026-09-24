using System;
using System.Collections.Generic;

namespace LibreKO.Domain;

public sealed class ClipUse
{
    public IReadOnlyCollection<int> LoopSlots { get; init; } = Array.Empty<int>();
    public IReadOnlyCollection<string> LoopNames { get; init; } = Array.Empty<string>();
    public bool LoopsAlsoPlayOnce { get; init; }
    public IReadOnlyCollection<int> OnceSlots { get; init; } = Array.Empty<int>();
    public IReadOnlyCollection<int> HoldSlots { get; init; } = Array.Empty<int>();
    public IReadOnlyCollection<string> HoldNames { get; init; } = Array.Empty<string>();
}

public sealed class ClipPlan
{
    public HashSet<string> Looping { get; } = new(StringComparer.Ordinal);
    public HashSet<string> OnceTwins { get; } = new(StringComparer.Ordinal);
    public HashSet<string> LoopTwins { get; } = new(StringComparer.Ordinal);

    public static ClipPlan For(IReadOnlySet<string> clips, IReadOnlyDictionary<int, string> byIndex, ClipUse use)
    {
        var plan = new ClipPlan();
        Collect(use.LoopSlots, use.LoopNames, clips, byIndex, plan.Looping);

        if (use.LoopsAlsoPlayOnce) plan.OnceTwins.UnionWith(plan.Looping);
        foreach (int slot in use.OnceSlots)
            if (byIndex.TryGetValue(slot, out var name) && plan.Looping.Contains(name)) plan.OnceTwins.Add(name);

        var hold = new HashSet<string>(StringComparer.Ordinal);
        Collect(use.HoldSlots, use.HoldNames, clips, byIndex, hold);
        foreach (string name in hold)
            if (!plan.Looping.Contains(name)) plan.LoopTwins.Add(name);
        return plan;
    }

    public static string? ReturnTo(string current, bool currentLoops, string lastLoop) =>
        current.Length > 0 && currentLoops ? current
        : lastLoop.Length > 0 ? lastLoop
        : null;

    private static void Collect(IReadOnlyCollection<int> slots, IReadOnlyCollection<string> names,
        IReadOnlySet<string> clips, IReadOnlyDictionary<int, string> byIndex, HashSet<string> into)
    {
        foreach (int slot in slots)
            if (byIndex.TryGetValue(slot, out var name)) into.Add(name);
        foreach (string name in names)
            if (clips.Contains(name)) into.Add(name);
    }
}
