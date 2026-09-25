using System.Collections.Generic;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class MapFxRulesTests
{
    private static readonly MapFxRules.Ranges Ranges = MapFxRules.Ranges.For(100f);

    [Fact]
    public void AmbientOffHidesEverything()
    {
        Assert.False(MapFxRules.Show(Ranges, 1f, true, true, ambientOn: false, picked: true));
    }

    [Fact]
    public void PickedEffectAlwaysShows()
    {
        Assert.True(MapFxRules.Show(Ranges, 1e9f, false, false, ambientOn: true, picked: true));
    }

    [Fact]
    public void NearEffectsShowOutsideTheFrustum()
    {
        Assert.True(MapFxRules.Show(Ranges, 4f, inFrustum: false, awake: false, true, false));
        Assert.False(MapFxRules.Show(Ranges, 400f, inFrustum: false, awake: false, true, false));
        Assert.True(MapFxRules.Show(Ranges, 400f, inFrustum: true, awake: false, true, false));
    }

    [Fact]
    public void AwakeEffectsSleepFartherOut()
    {
        float between = 110f * 110f;
        Assert.False(MapFxRules.Show(Ranges, between, true, awake: false, true, false));
        Assert.True(MapFxRules.Show(Ranges, between, true, awake: true, true, false));
        Assert.True(MapFxRules.Margin(true) > MapFxRules.Margin(false));
    }

    [Fact]
    public void WakeQueueSortsNearestFirst()
    {
        var queue = new List<(float D2, int Index)> { (9f, 0), (1f, 1), (4f, 2) };
        queue.Sort(MapFxRules.NearestFirst.Instance);
        Assert.Equal(new[] { 1, 2, 0 }, queue.ConvertAll(q => q.Index));
    }

    [Fact]
    public void FrustumContainsWhatTheCameraSees()
    {
        var frustum = new FrustumPlanes();
        frustum.Update(Projection.CreatePerspective(70f, 16f / 9f, 0.1f, 100f, false), Transform3D.Identity);
        Assert.True(frustum.Contains(new Vector3(0f, 0f, -10f), 0f));
        Assert.False(frustum.Contains(new Vector3(0f, 0f, 10f), 0f));
        Assert.False(frustum.Contains(new Vector3(100f, 0f, -10f), 0f));
        Assert.False(frustum.Contains(new Vector3(0f, 0f, -200f), 0f));
        Assert.True(frustum.Contains(new Vector3(0f, 0f, 10f), 20f));
    }

    [Fact]
    public void FrustumFollowsTheCameraTransform()
    {
        var frustum = new FrustumPlanes();
        var camera = new Transform3D(new Basis(Vector3.Up, Mathf.Pi), new Vector3(5f, 0f, 0f));
        frustum.Update(Projection.CreatePerspective(70f, 1f, 0.1f, 100f, false), camera);
        Assert.True(frustum.Contains(new Vector3(5f, 0f, 10f), 0f));
        Assert.False(frustum.Contains(new Vector3(5f, 0f, -10f), 0f));
    }
}
