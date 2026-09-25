using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class MoveCoalescerTests
{
    private const long Budget = 10;
    private const long MaxDeferral = 100;
    private const long ApplyCost = 4;

    private sealed class Clock
    {
        public long Now;
        public long Read() => Now;
    }

    private static List<(int Id, int Move)> FlushAll(MoveCoalescer<int> moves)
    {
        var applied = new List<(int, int)>();
        moves.FlushAll((id, move) => applied.Add((id, move)));
        return applied;
    }

    private static List<(int Id, int Move)> Drain(MoveCoalescer<int> moves, Clock clock)
    {
        var applied = new List<(int, int)>();
        moves.Drain((id, move) => { applied.Add((id, move)); clock.Now += ApplyCost; },
            new FrameBudget(clock.Read, Budget, MaxDeferral));
        return applied;
    }

    [Fact]
    public void OnlyTheNewestMoveOfAnEntityIsApplied()
    {
        var moves = new MoveCoalescer<int>();
        moves.Add(7, 1, 0);
        moves.Add(7, 2, 0);
        moves.Add(7, 3, 0);

        Assert.Equal([(7, 3)], FlushAll(moves));
    }

    [Fact]
    public void EntitiesAreAppliedInTheOrderTheyFirstMoved()
    {
        var moves = new MoveCoalescer<int>();
        moves.Add(1, 10, 0);
        moves.Add(2, 20, 0);
        moves.Add(1, 11, 0);
        moves.Add(3, 30, 0);

        Assert.Equal([(1, 11), (2, 20), (3, 30)], FlushAll(moves));
    }

    [Fact]
    public void FlushingOneEntityLeavesTheOthersPending()
    {
        var moves = new MoveCoalescer<int>();
        moves.Add(1, 10, 0);
        moves.Add(2, 20, 0);

        var applied = new List<(int, int)>();
        moves.Flush(2, (id, move) => applied.Add((id, move)));
        moves.Flush(2, (id, move) => applied.Add((id, move)));

        Assert.Equal([(2, 20)], applied);
        Assert.Equal([(1, 10)], FlushAll(moves));
    }

    [Fact]
    public void AMoveAfterAFlushIsNotMergedIntoTheFlushedOne()
    {
        var moves = new MoveCoalescer<int>();
        var applied = new List<(int, int)>();
        moves.Add(1, 10, 0);
        moves.Flush(1, (id, move) => applied.Add((id, move)));
        moves.Add(1, 11, 0);
        applied.AddRange(FlushAll(moves));

        Assert.Equal([(1, 10), (1, 11)], applied);
    }

    [Fact]
    public void TheBudgetCarriesMovesOverAndNewerMovesReplaceThem()
    {
        var clock = new Clock();
        var moves = new MoveCoalescer<int>();
        for (int id = 1; id <= 6; id++) moves.Add(id, id * 10, clock.Now);

        Assert.Equal([(1, 10), (2, 20), (3, 30)], Drain(moves, clock));

        moves.Add(5, 51, clock.Now);
        Assert.Equal([(4, 40), (5, 51), (6, 60)], Drain(moves, clock));
        Assert.Empty(FlushAll(moves));
    }

    [Fact]
    public void AReplacedMoveKeepsItsAgeSoItIsCaughtUpFaster()
    {
        var fresh = new MoveCoalescer<int>();
        var freshClock = new Clock();
        for (int id = 1; id <= 50; id++) fresh.Add(id, 0, freshClock.Now);

        var clock = new Clock();
        var moves = new MoveCoalescer<int>();
        for (int id = 1; id <= 50; id++) moves.Add(id, 0, clock.Now);
        clock.Now += MaxDeferral;
        for (int id = 1; id <= 50; id++) moves.Add(id, 1, clock.Now);

        long frameStart = clock.Now;
        int caughtUp = Drain(moves, clock).Count;

        Assert.True(caughtUp > Drain(fresh, freshClock).Count);
        Assert.True(caughtUp < 50, "an old backlog is spread over frames, not run in one");
        Assert.True(clock.Now - frameStart <= FrameBudget.MaxCatchUp * Budget + ApplyCost);
    }

    [Fact]
    public void ManyFlushesAndAddsStayConsistentWithAReferenceModel()
    {
        var random = new Random(1234);
        var moves = new MoveCoalescer<int>();
        var pending = new Dictionary<int, int>();
        var order = new List<int>();
        for (int step = 0; step < 20000; step++)
        {
            int id = random.Next(40);
            int roll = random.Next(10);
            if (roll < 6)
            {
                moves.Add(id, step, 0);
                if (!pending.ContainsKey(id)) order.Add(id);
                pending[id] = step;
            }
            else if (roll < 9)
            {
                int? applied = null;
                moves.Flush(id, (_, move) => applied = move);
                Assert.Equal(pending.TryGetValue(id, out int expected) ? expected : null, applied);
                pending.Remove(id);
                order.Remove(id);
            }
            else
            {
                var expected = order.Select(o => (o, pending[o])).ToList();
                Assert.Equal(expected, FlushAll(moves));
                pending.Clear();
                order.Clear();
            }
        }
    }
}
