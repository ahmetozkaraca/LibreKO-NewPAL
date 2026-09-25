using System.Collections.Generic;
using Godot;
using LibreKO.Crowd;
using Xunit;

namespace LibreKO.Tests;

public class CrowdAnchorsTests
{
    private const int Slot = 2;
    private const int Body = 7;
    private const int Hair = 9;

    private static float[] Place(Vector3 at, float radius = 1f, float alpha = 1f)
    {
        var entities = new float[(Slot + 1) * CrowdPacking.FloatsPerEntity];
        CrowdPacking.WritePlacement(entities, Slot, new CrowdPose
        {
            Position = at, Scale = 1f, CullRadius = radius, Alpha = alpha,
        });
        return entities;
    }

    private static List<CrowdGrow> Sweep(CrowdAnchors anchors, float[] entities)
    {
        var grows = new List<CrowdGrow>();
        anchors.Sweep(entities, Slot + 1, grows);
        return grows;
    }

    private static CrowdAnchors Joined()
    {
        var anchors = new CrowdAnchors();
        anchors.Join(Slot, Body);
        anchors.Join(Slot, Hair);
        return anchors;
    }

    [Fact]
    public void ANewMemberGrowsEveryBucketItBelongsTo()
    {
        var grows = Sweep(Joined(), Place(new Vector3(3, 0, 4)));

        Assert.Equal(new[] { Body, Hair }, grows.ConvertAll(g => g.Bucket));
        Assert.All(grows, g => Assert.Equal(new Vector3(3, 0, 4), g.Center));
    }

    [Fact]
    public void SmallMovesDoNotGrowTheBuckets()
    {
        var anchors = Joined();
        Sweep(anchors, Place(Vector3.Zero));

        Assert.Empty(Sweep(anchors, Place(new Vector3(CrowdAnchors.Drift, 0, -CrowdAnchors.Drift))));
    }

    [Fact]
    public void LeavingTheDriftReanchorsTheMember()
    {
        var anchors = Joined();
        Sweep(anchors, Place(Vector3.Zero));

        Assert.Equal(2, Sweep(anchors, Place(new Vector3(CrowdAnchors.Drift * 2, 0, 0))).Count);
        Assert.Empty(Sweep(anchors, Place(new Vector3(CrowdAnchors.Drift * 2, 0, 0))));
    }

    [Fact]
    public void AWiderReachReanchorsTheMember()
    {
        var anchors = Joined();
        Sweep(anchors, Place(Vector3.Zero, radius: 1f));

        Assert.Equal(2, Sweep(anchors, Place(Vector3.Zero, radius: 2f)).Count);
    }

    [Fact]
    public void AHiddenMemberIsLeftOutAndGrowsAgainWhenShown()
    {
        var anchors = Joined();
        Sweep(anchors, Place(Vector3.Zero));

        Assert.Empty(Sweep(anchors, Place(Vector3.Zero, alpha: 0f)));
        var members = new CrowdMembers();
        members.Set(Slot, 0);
        var bounds = new CrowdBounds();
        anchors.Fit(members, ref bounds);
        Assert.True(bounds.Empty);

        Assert.Equal(2, Sweep(anchors, Place(Vector3.Zero)).Count);
    }

    [Fact]
    public void ALeftBucketIsNoLongerGrown()
    {
        var anchors = Joined();
        anchors.Leave(Slot, Hair);

        Assert.Equal(new[] { Body }, Sweep(anchors, Place(Vector3.Zero)).ConvertAll(g => g.Bucket));
    }

    [Fact]
    public void GrownAndRefitBoundsKeepEveryDriftedPositionInside()
    {
        var anchors = Joined();
        var grow = Sweep(anchors, Place(Vector3.Zero, radius: 1f))[0];
        var grown = new CrowdBounds();
        grown.Add(grow.Center, grow.Reach);
        var members = new CrowdMembers();
        members.Set(Slot, 0);
        var refit = new CrowdBounds();
        anchors.Fit(members, ref refit);

        var drifted = new Vector3(CrowdAnchors.Drift, -CrowdAnchors.Drift, CrowdAnchors.Drift);
        Assert.Empty(Sweep(anchors, Place(drifted, radius: 1f)));
        var reach = new CrowdBounds();
        reach.Add(drifted, 1f);
        Assert.True(grown.Tight.Encloses(reach.Tight));
        Assert.True(refit.Tight.Encloses(reach.Tight));
    }
}
