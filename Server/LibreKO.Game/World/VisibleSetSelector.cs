using System.Buffers;

namespace LibreKO.Game.World;

public readonly record struct VisibleCandidate(int CharacterId, float DistanceSquared, bool Always, bool Boosted = false);

public static class VisibleSetSelector
{
    private readonly record struct Ranked(float Key, int CharacterId, int Index);

    public static void Select(
        ReadOnlySpan<VisibleCandidate> candidates,
        Func<int, bool> shown,
        int cap,
        float hysteresis,
        float boost,
        List<int> chosen)
    {
        chosen.Clear();
        if (candidates.Length <= cap)
        {
            for (var index = 0; index < candidates.Length; index++)
                chosen.Add(index);
            return;
        }

        var keepBonus = hysteresis * hysteresis;
        var boostBonus = boost * boost;
        var pool = ArrayPool<Ranked>.Shared.Rent(candidates.Length);
        try
        {
            var ranked = 0;
            for (var index = 0; index < candidates.Length; index++)
            {
                var candidate = candidates[index];
                if (candidate.Always)
                {
                    chosen.Add(index);
                    continue;
                }

                var key = candidate.DistanceSquared;
                if (candidate.Boosted)
                    key /= boostBonus;
                if (shown(candidate.CharacterId))
                    key /= keepBonus;
                pool[ranked++] = new Ranked(key, candidate.CharacterId, index);
            }

            var room = cap - chosen.Count;
            if (room <= 0)
                return;

            var span = pool.AsSpan(0, ranked);
            if (ranked > room)
                SelectSmallest(span, room);

            foreach (var entry in span[..Math.Min(room, ranked)])
                chosen.Add(entry.Index);
        }
        finally
        {
            ArrayPool<Ranked>.Shared.Return(pool);
        }
    }

    private static void SelectSmallest(Span<Ranked> items, int count)
    {
        var low = 0;
        var high = items.Length - 1;
        while (low < high)
        {
            var pivot = Partition(items, low, high);
            if (pivot == count)
                return;
            if (pivot < count)
                low = pivot + 1;
            else
                high = pivot - 1;
        }
    }

    private static int Partition(Span<Ranked> items, int low, int high)
    {
        var middle = low + (high - low) / 2;
        (items[middle], items[high]) = (items[high], items[middle]);
        var pivot = items[high];
        var store = low;
        for (var index = low; index < high; index++)
        {
            if (!Precedes(items[index], pivot))
                continue;

            (items[index], items[store]) = (items[store], items[index]);
            store++;
        }

        (items[store], items[high]) = (items[high], items[store]);
        return store;
    }

    private static bool Precedes(Ranked a, Ranked b) =>
        a.Key < b.Key || (a.Key == b.Key && a.CharacterId < b.CharacterId);
}
