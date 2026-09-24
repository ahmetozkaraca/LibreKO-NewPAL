using System.Collections.Generic;

namespace LibreKO;

public sealed class FxCastGrades
{
    public const double HoldSeconds = 8.0;
    public const int PruneAbove = 256;

    private readonly Dictionary<(int Caster, int Skill), (FxGrade Grade, double At)> _granted = new();
    private readonly List<(int Caster, int Skill)> _stale = new();

    public int Count => _granted.Count;

    public bool TryRecall(int caster, int skill, double now, out FxGrade grade)
    {
        if (_granted.TryGetValue((caster, skill), out var entry) && now - entry.At < HoldSeconds)
        {
            grade = entry.Grade;
            return true;
        }
        grade = FxGrade.Skip;
        return false;
    }

    public void Remember(int caster, int skill, FxGrade grade, double now)
    {
        if (grade == FxGrade.Skip) return;
        _granted[(caster, skill)] = (grade, now);
        if (_granted.Count > PruneAbove) Prune(now);
    }

    public void Forget(int caster, int skill) => _granted.Remove((caster, skill));

    private void Prune(double now)
    {
        _stale.Clear();
        foreach (var (key, entry) in _granted)
            if (now - entry.At >= HoldSeconds) _stale.Add(key);
        foreach (var key in _stale) _granted.Remove(key);
    }
}
