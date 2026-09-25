using Xunit;

namespace LibreKO.Tests;

public class NearestSetTests
{
    private sealed class Item
    {
        public Item(float distance) => Distance = distance;
        public float Distance { get; }
    }

    [Fact]
    public void OnlyTheNearestOffersOfTheLastRoundAreChosen()
    {
        var set = new NearestSet<Item>(3);
        var items = new[] { new Item(9f), new Item(1f), new Item(7f), new Item(3f), new Item(5f) };
        foreach (var item in items) set.Offer(item, item.Distance);

        Assert.False(set.Contains(items[1]));
        set.Commit();

        Assert.True(set.Contains(items[1]));
        Assert.True(set.Contains(items[3]));
        Assert.True(set.Contains(items[4]));
        Assert.False(set.Contains(items[0]));
        Assert.False(set.Contains(items[2]));
    }

    [Fact]
    public void ARoundWithoutOffersChoosesNothing()
    {
        var set = new NearestSet<Item>(2);
        var item = new Item(1f);
        set.Offer(item, item.Distance);
        set.Commit();

        set.Commit();

        Assert.False(set.Contains(item));
    }

    [Fact]
    public void FewerOffersThanTheCapacityAreAllChosen()
    {
        var set = new NearestSet<Item>(8);
        var near = new Item(2f);
        var far = new Item(20f);
        set.Offer(far, far.Distance);
        set.Offer(near, near.Distance);

        set.Commit();

        Assert.True(set.Contains(near));
        Assert.True(set.Contains(far));
    }
}
