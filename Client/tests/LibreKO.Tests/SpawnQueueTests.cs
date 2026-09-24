using System.Collections.Generic;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class SpawnQueueTests
{
    private static SpawnQueue<float> QueueOf(params (int Id, float Distance)[] entries)
    {
        var queue = new SpawnQueue<float>();
        foreach (var (id, distance) in entries) queue.Add(id, distance);
        return queue;
    }

    [Fact]
    public void TheNearestEntityIsBuiltFirst()
    {
        var queue = QueueOf((1, 50f), (2, 5f), (3, 20f));
        var built = new List<int>();

        queue.Drain(d => d * d, (id, _) => { built.Add(id); return true; }, () => 0);

        Assert.Equal(new[] { 2, 3, 1 }, built);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void EqualDistancesKeepArrivalOrder()
    {
        var queue = QueueOf((7, 10f), (3, 10f), (5, 10f));
        var built = new List<int>();

        queue.Drain(d => d, (id, _) => { built.Add(id); return true; }, () => 0);

        Assert.Equal(new[] { 7, 3, 5 }, built);
    }

    [Fact]
    public void ARefreshedSnapshotKeepsItsPlaceAndUsesTheNewData()
    {
        var queue = QueueOf((1, 10f), (2, 20f));
        queue.Add(1, 99f);
        var built = new List<(int, float)>();

        queue.Drain(_ => 0f, (id, item) => { built.Add((id, item)); return true; }, () => 0);

        Assert.Equal(new[] { (1, 99f), (2, 20f) }, built);
    }

    [Fact]
    public void AnEntryThatIsNotReadyStaysQueued()
    {
        var queue = QueueOf((1, 1f), (2, 2f));

        int taken = queue.Drain(d => d, (id, _) => id == 2, () => 0);

        Assert.Equal(1, taken);
        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public void BuildingStopsOnceTheFrameBudgetIsSpent()
    {
        var queue = QueueOf((1, 1f), (2, 2f), (3, 3f));
        double clock = 0;
        var built = new List<int>();

        queue.Drain(d => d, (id, _) =>
        {
            built.Add(id);
            clock += SpawnQueue<float>.BaseBudgetMs * 0.6;
            return true;
        }, () => clock);

        Assert.Equal(new[] { 1, 2 }, built);
        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public void ARemovedEntryIsNeverBuilt()
    {
        var queue = QueueOf((1, 1f), (2, 2f));
        Assert.True(queue.Remove(1));
        var built = new List<int>();

        queue.Drain(d => d, (id, _) => { built.Add(id); return true; }, () => 0);

        Assert.Equal(new[] { 2 }, built);
    }

    [Fact]
    public void TheBudgetGrowsWithABacklogUpToACap()
    {
        double small = SpawnQueue<float>.BudgetMs(1);
        double backlog = SpawnQueue<float>.BudgetMs(SpawnQueue<float>.BacklogStart + 10);
        double huge = SpawnQueue<float>.BudgetMs(10_000);

        Assert.Equal(SpawnQueue<float>.BaseBudgetMs, small);
        Assert.True(backlog > small);
        Assert.Equal(SpawnQueue<float>.MaxBudgetMs, huge);
    }
}
