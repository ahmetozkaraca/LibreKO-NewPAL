using System.Collections.Generic;
using Godot;

namespace LibreKO;

public sealed class FxImpactMerger
{
    public const float CellSize = 2f;
    public const double WindowSeconds = 0.1;
    public const int PruneAbove = 256;

    private readonly Dictionary<(string Name, int X, int Y, int Z), double> _last = new();
    private readonly List<(string Name, int X, int Y, int Z)> _stale = new();

    public bool Admit(string name, Vector3 at, double now)
    {
        var key = (name, Cell(at.X), Cell(at.Y), Cell(at.Z));
        if (_last.TryGetValue(key, out double last) && now - last < WindowSeconds) return false;
        _last[key] = now;
        if (_last.Count > PruneAbove) Prune(now);
        return true;
    }

    private void Prune(double now)
    {
        _stale.Clear();
        foreach (var (key, at) in _last)
            if (now - at >= WindowSeconds) _stale.Add(key);
        foreach (var key in _stale) _last.Remove(key);
    }

    private static int Cell(float v) => Mathf.FloorToInt(v / CellSize);
}
