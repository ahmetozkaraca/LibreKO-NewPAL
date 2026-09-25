using Godot;
using Xunit;

namespace LibreKO.Tests;

public class FxRuntimeTests
{
    private const float Tolerance = 1e-4f;

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(expected.DistanceTo(actual) < Tolerance, $"{expected} != {actual}");

    [Fact]
    public void AFixedPinRidesTheBoneFrame()
    {
        var bone = new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 2f), new Vector3(1f, 2f, 3f));
        var pin = FxPin.Fixed(new Vector3(0f, 0f, 1f));

        var world = pin.Place(bone, Basis.Identity);

        Near(bone * new Vector3(0f, 0f, 1f), world.Origin);
        Assert.Equal(bone.Basis, world.Basis);
    }

    [Fact]
    public void AnAimedPinFacesAlongTheBoneWhenTheFacingIsKnown()
    {
        var bone = new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 2f).Scaled(Vector3.One * 2f), Vector3.Zero);
        var pin = FxPin.Aimed(Vector3.Zero, Vector3.Back, inheritScale: false);
        pin.FacingKnown = true;

        var world = pin.Place(bone, Basis.Identity);

        Near((bone.Basis * Vector3.Back).Normalized(), (world.Basis * Vector3.Back).Normalized());
        Near(Vector3.One, world.Basis.Scale);
    }

    [Fact]
    public void AnAimedPinInheritsTheAnchorScaleAndFollowsTheFacingNode()
    {
        var anchor = new Transform3D(Basis.Identity.Scaled(Vector3.One * 3f), new Vector3(5f, 0f, 0f));
        var facing = new Basis(Vector3.Up, Mathf.Pi);
        var pin = FxPin.Aimed(new Vector3(0f, 1f, 0f), Vector3.Back, inheritScale: true);

        var world = pin.Place(anchor, facing);

        Near(new Vector3(5f, 3f, 0f), world.Origin);
        Near(facing * Vector3.Back, (world.Basis * Vector3.Back).Normalized());
        Assert.Equal(3f, world.Basis.Scale.Y, 3);
    }

    [Fact]
    public void AimingMapsTheForwardAxisOntoTheDirection()
    {
        var dir = new Vector3(1f, 1f, 0f).Normalized();

        Near(dir, FxPin.AimBasis(dir) * Vector3.Back);
        Assert.Equal(Basis.Identity, FxPin.AimBasis(Vector3.Zero));
    }

    [Fact]
    public void AFlightStepsTowardItsAimAndStopsOnArrival()
    {
        var flight = FxFlight.Launch(Transform3D.Identity, Vector3.Right, speed: 10f);
        Assert.True(flight.Flying);

        Assert.True(flight.Step(new Vector3(10f, 0f, 0f), 0.1f));
        Near(new Vector3(1f, 0f, 0f), flight.At.Origin);
        Near(Vector3.Right, flight.At.Basis * Vector3.Back);

        flight.At = new Transform3D(Basis.Identity, new Vector3(9.8f, 0f, 0f));
        Assert.False(flight.Step(new Vector3(10f, 0f, 0f), 0.1f));
    }

    [Fact]
    public void AFlightGivesUpAfterItsMaximumTime()
    {
        var flight = FxFlight.Launch(Transform3D.Identity, Vector3.Right, speed: 1f);

        Assert.False(flight.Step(new Vector3(1000f, 0f, 0f), FxFlight.DefaultMaxTime + 0.1f));
    }

    [Fact]
    public void DriftIsAVelocityThatIgnoresTeleports()
    {
        Near(new Vector3(10f, 0f, 0f), FxDrift.Of(new Vector3(1f, 0f, 0f), 0.1f));
        Assert.Equal(FxDrift.MaxSpeed, FxDrift.Of(new Vector3(5f, 0f, 0f), 0.01f).Length(), 3);
        Assert.Equal(Vector3.Zero, FxDrift.Of(new Vector3(FxDrift.TeleportDistance, 0f, 0f), 0.1f));
        Assert.Equal(Vector3.Zero, FxDrift.Of(Vector3.One, 0f));
    }

    [Fact]
    public void AReallocatedBucketUploadsWhole()
    {
        var slots = new FxSlots();
        var records = new FxBucketRecords();
        records.Add(slots.Allocate(), 1f, 0f);
        records.Write(slots);

        Assert.Equal(new FxUploadPlan(0, 1, true), records.Plan());
    }

    [Fact]
    public void ACleanBucketUploadsNothing()
    {
        var slots = new FxSlots();
        var records = new FxBucketRecords();
        records.Add(slots.Allocate(), 1f, 0f);
        records.Write(slots);
        records.Uploaded();
        records.Write(slots);

        Assert.True(records.Plan().Empty);
    }

    [Fact]
    public void AFewTouchedRecordsUploadOneAlignedChunk()
    {
        var slots = new FxSlots();
        var records = new FxBucketRecords();
        var ids = new int[FxBucketRecords.InitialCapacity];
        for (int i = 0; i < ids.Length; i++) ids[i] = records.Add(slots.Allocate(), 1f, i);
        records.Write(slots);
        records.Uploaded();

        records.Touch(ids[FxBucketRecords.UploadChunk + 1]);
        records.Touch(ids[FxBucketRecords.UploadChunk + 3]);
        records.Write(slots);

        Assert.Equal(new FxUploadPlan(FxBucketRecords.UploadChunk, FxBucketRecords.UploadChunk, false), records.Plan());
    }

    [Fact]
    public void AMostlyTouchedBucketUploadsWhole()
    {
        var slots = new FxSlots();
        var records = new FxBucketRecords();
        var ids = new int[FxBucketRecords.InitialCapacity];
        for (int i = 0; i < ids.Length; i++) ids[i] = records.Add(slots.Allocate(), 1f, i);
        records.Write(slots);
        records.Uploaded();

        records.Touch(ids[0]);
        records.Touch(ids[^1]);
        records.Write(slots);

        Assert.Equal(new FxUploadPlan(0, ids.Length, true), records.Plan());
    }

    [Fact]
    public void APartialUploadNeverRunsPastTheBuffer()
    {
        var slots = new FxSlots();
        var records = new FxBucketRecords();
        var ids = new int[FxBucketRecords.InitialCapacity];
        for (int i = 0; i < ids.Length; i++) ids[i] = records.Add(slots.Allocate(), 1f, i);
        records.Write(slots);
        records.Uploaded();

        records.Touch(ids[FxBucketRecords.InitialCapacity - FxBucketRecords.UploadChunk - 2]);
        records.Touch(ids[FxBucketRecords.InitialCapacity - FxBucketRecords.UploadChunk + 2]);
        records.Write(slots);
        var plan = records.Plan();

        Assert.False(plan.Whole);
        Assert.True(plan.From + plan.Count <= records.Capacity);
        Assert.True(plan.From <= records.DirtyFrom && plan.From + plan.Count >= records.DirtyTo);
    }

    [Fact]
    public void CellsSplitTheWorldIntoFixedSquares()
    {
        Assert.Equal(new FxCell(0, 0), FxCell.Of(new Vector3(1f, 50f, FxCell.Size - 1f)));
        Assert.Equal(new FxCell(-1, 1), FxCell.Of(new Vector3(-0.5f, 0f, FxCell.Size + 1f)));
    }

    [Theory]
    [InlineData(40, FxGrade.Full, 40)]
    [InlineData(40, FxGrade.Lite, 16)]
    [InlineData(10, FxGrade.Core, 3)]
    [InlineData(1, FxGrade.Core, 1)]
    public void GradesDrawFewerParticles(int amount, FxGrade grade, int drawn) =>
        Assert.Equal(drawn, FxGrades.Drawn(amount, grade));

    [Fact]
    public void TheShaderClockRebasesAfterItsSpan()
    {
        const double span = 2048.0;
        Assert.False(FxEpoch.Due(100.0, 0.0, span));
        Assert.True(FxEpoch.Due(span + 1.0, 1.0, span));
    }

    [Fact]
    public void LayeredMeshesRepeatVerticesAndOffsetIndices()
    {
        var verts = new[] { Vector3.Zero, Vector3.Up, Vector3.Right };

        Assert.Equal(new[] { Vector3.Zero, Vector3.Up, Vector3.Right, Vector3.Zero, Vector3.Up, Vector3.Right },
            FxLayers.Repeat(verts, 2));
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, FxLayers.Indices(FxLayers.Sequence(3), 3, 2));
        Assert.Equal(new Vector2(1f, 0f), FxLayers.LayerIds(3, 2)[4]);
    }

    [Fact]
    public void PlugListsParseBonePositionScaleAndDirection()
    {
        var plugs = FxDefinitionParser.ParsePlugs(
            """{"parts":[{"fx":"a","bone":3,"p":[1,2,3,4],"scale":0,"dir":[0,0,1]},{"fx":"","bone":1},{"fx":"b"}]}""");

        Assert.Equal(2, plugs.Length);
        Assert.Equal(new FxPlugDef("a", 3, new Vector3(1f, 2f, 3f), 1f, new Vector3(0f, 0f, 1f)), plugs[0]);
        Assert.Equal(-1, plugs[1].Bone);
        Assert.Empty(FxDefinitionParser.ParsePlugs("not json"));
    }

    [Fact]
    public void PlugSetsKeepOneListPerVariant()
    {
        var sets = FxDefinitionParser.ParsePlugSets(
            """{"120":{"r":[{"fx":"x","bone":2,"scale":2}],"l":[]},"bad":{}}""", new[] { "r", "l", "rk" });

        var set = Assert.Single(sets).Value;
        Assert.Equal(3, set.Length);
        Assert.Equal(2f, Assert.Single(set[0]).Scale);
        Assert.Empty(set[1]);
        Assert.Empty(set[2]);
    }

    [Fact]
    public void IdTablesMapNumbersToNames()
    {
        var names = FxDefinitionParser.ParseIdTable("""{"32160":"gm_aura","x":"skip","7":3}""");

        Assert.Equal("gm_aura", Assert.Single(names).Value);
    }

    [Fact]
    public void DefinitionBoundsAreMeasuredOncePerScale()
    {
        var def = FxDefinitionParser.Parse(
            """{"parts":[{"type":"BillBoard","tex":["b"],"life":0.3,"sizeW":2.0,"sizeH":2.0}]}""")!;

        var once = def.Bounds(1f);
        def.Parts[0].SizeW = 50f;

        Assert.Equal(once, def.Bounds(1f));
        Assert.NotEqual(once, def.Bounds(2f));
    }
}
