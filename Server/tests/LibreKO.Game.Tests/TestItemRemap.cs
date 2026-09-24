using LibreKO.Common.Domain.Services;

namespace LibreKO.Game.Tests;

internal sealed class TestItemRemap(IReadOnlyDictionary<int, int> remap) : IItemRemap
{
    public static TestItemRemap None { get; } = new(new Dictionary<int, int>());

    public int Resolve(int itemId) => remap.TryGetValue(itemId, out var replacement) ? replacement : itemId;

    public bool IsRetired(int itemId) => remap.TryGetValue(itemId, out var replacement) && replacement == 0;
}
