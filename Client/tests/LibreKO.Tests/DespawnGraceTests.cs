using System.Collections.Generic;
using System.Linq;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class DespawnGraceTests
{
    [Fact]
    public void AnEntityThatComesBackInTimeIsReclaimed()
    {
        var grace = new DespawnGrace<string>();
        grace.Park(4, "body", 10.0);

        Assert.True(grace.TryReclaim(4, out var body));
        Assert.Equal("body", body);
        Assert.Equal(0, grace.Count);
    }

    [Fact]
    public void EveryParkedEntityCanBeVisited()
    {
        var grace = new DespawnGrace<string>();
        grace.Park(4, "a", 10.0);
        grace.Park(5, "b", 11.0);
        var seen = new List<string>();

        grace.ForEach(seen.Add);

        Assert.Equal(new[] { "a", "b" }, seen.OrderBy(s => s));
        Assert.Equal(2, grace.Count);
    }

    [Fact]
    public void AnUnknownIdIsNotReclaimed()
    {
        var grace = new DespawnGrace<string>();

        Assert.False(grace.TryReclaim(4, out _));
    }

    [Fact]
    public void ParkedEntitiesExpireAfterTheGraceWindow()
    {
        var grace = new DespawnGrace<string>();
        grace.Park(1, "early", 0.0);
        grace.Park(2, "late", 3.0);
        var expired = new List<string>();

        grace.TakeExpired(DespawnGrace<string>.Seconds, expired, int.MaxValue);

        Assert.Equal(new[] { "early" }, expired);
        Assert.False(grace.TryReclaim(1, out _));
        Assert.True(grace.TryReclaim(2, out _));
    }

    [Fact]
    public void NothingExpiresInsideTheWindow()
    {
        var grace = new DespawnGrace<string>();
        grace.Park(1, "body", 0.0);
        var expired = new List<string>();

        grace.TakeExpired(DespawnGrace<string>.Seconds * 0.5, expired, int.MaxValue);

        Assert.Empty(expired);
        Assert.Equal(1, grace.Count);
    }

    [Fact]
    public void ExpiryIsBudgetedAndTheRestWaitsForTheNextFrame()
    {
        var grace = new DespawnGrace<string>();
        for (int i = 0; i < 5; i++) grace.Park(i, $"body{i}", 0.0);
        var expired = new List<string>();

        grace.TakeExpired(DespawnGrace<string>.Seconds, expired, 2);

        Assert.Equal(2, expired.Count);
        Assert.Equal(3, grace.Count);
        grace.TakeExpired(DespawnGrace<string>.Seconds, expired, 10);
        Assert.Equal(5, expired.Count);
        Assert.Equal(0, grace.Count);
    }
}
