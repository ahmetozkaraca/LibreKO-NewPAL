using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private const string BenchCommand = "bench";

    internal readonly record struct BenchCounts(int Players, int Npcs, int Shown);

    internal bool BenchReady => _worldReady;

    internal BenchCounts BenchEntityCounts()
    {
        int players = 0, npcs = 0, shown = 0;
        foreach (var e in _ents.Values)
        {
            if (e.IsNpc) npcs++;
            else players++;
            if (e.Body.Visible) shown++;
        }
        return new BenchCounts(players, npcs, shown);
    }

    private bool TryBenchCommand(string[] parts)
    {
        if (parts.Length == 0 || !parts[0].Equals(BenchCommand, System.StringComparison.OrdinalIgnoreCase))
            return false;
        double seconds = parts.Length > 1 && double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double s) ? s : BenchPlan.DefaultRecordSeconds;
        int crowd = parts.Length > 2 && int.TryParse(parts[2], out int c) ? c : BenchPlan.DefaultCrowd;
        BenchRunner.Start(this, BenchPlan.Manual(seconds, crowd));
        Chat?.Info($"Benchmark: {crowd} phantom players, {BenchPlan.DefaultWarmupSeconds:0} s warm-up, {seconds:0} s recording.");
        return true;
    }
}
