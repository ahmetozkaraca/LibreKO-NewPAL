using System.Collections.Generic;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class FxInstancingTests
{
    private sealed class Capped : IFxCapped
    {
        public int CapSlot { get; set; } = -1;
        public Vector3 CapPosition { get; init; }
        public bool CapForced { get; init; }
        public bool CapExcluded { get; init; }
        public bool Allowed { get; private set; } = true;
        public void SetCapAllowed(bool allowed) => Allowed = allowed;
    }

    private const string Mixed = """
    {"name":"mixed","life":0.0,"parts":[
      {"type":"Mesh","tex":[],"life":2.0,"meshRef":"shell","unitScale":[1,1,1],"initPos":[0,1,0]},
      {"type":"Particles","tex":["p"],"life":0.5,"lifeMax":0.2,"speed":2.0,"emitBoxExtent":[1,0,1]},
      {"type":"BillBoard","tex":["b"],"life":0.3,"fadeOut":0.1,"sizeW":2.0,"sizeH":2.0},
      {"type":"BottomBoard","flat":true,"tex":["g"],"life":1.0,"sizeW":6.0,"sizeH":6.0}
    ]}
    """;

    [Fact]
    public void SlotsAreReusedAndReset()
    {
        var slots = new FxSlots();
        int a = slots.Allocate();
        slots.Alpha[a] = 0.2f;
        slots.Shown[a] = true;
        slots.Release(a);

        int b = slots.Allocate();
        Assert.Equal(a, b);
        Assert.Equal(1f, slots.Alpha[b]);
        Assert.False(slots.Shown[b]);
        Assert.Equal(1, slots.Count);
    }

    [Fact]
    public void SlotsGrowPastTheirInitialCapacity()
    {
        var slots = new FxSlots();
        for (int i = 0; i <= FxSlots.InitialCapacity; i++) slots.Allocate();

        Assert.True(slots.Capacity > FxSlots.InitialCapacity);
        Assert.Equal(FxSlots.InitialCapacity + 1, slots.Count);
    }

    [Fact]
    public void RecordIdsSurviveRemovingOtherRecords()
    {
        var records = new FxBucketRecords();
        int a = records.Add(slot: 10, 1f, 0f, 1f);
        int b = records.Add(slot: 11, 1f, 0f, 1f);
        int c = records.Add(slot: 12, 1f, 0f, 1f);

        records.Remove(a);
        Assert.Equal(2, records.Count);
        Assert.Equal(11, records.SlotOf(b));
        Assert.Equal(12, records.SlotOf(c));

        int d = records.Add(slot: 13, 1f, 0f, 1f);
        Assert.Equal(a, d);
        Assert.Equal(13, records.SlotOf(d));
        Assert.Equal(12, records.SlotOf(c));
    }

    [Fact]
    public void WritingPacksTheInstanceLayoutAndHidesUnshownSlots()
    {
        var slots = new FxSlots();
        int shown = slots.Allocate();
        int hidden = slots.Allocate();
        var basis = new Basis(Vector3.Up, 0.5f).Scaled(new Vector3(2f, 2f, 2f));
        slots.World[shown] = new Transform3D(basis, new Vector3(1f, 2f, 3f));
        slots.Drift[shown] = new Vector3(0.5f, 0f, -0.5f);
        slots.Spawn[shown] = 42f;
        slots.Alpha[shown] = 0.75f;
        slots.Density[shown] = 0.5f;
        slots.Radius[shown] = 1f;
        slots.Shown[shown] = true;
        var records = new FxBucketRecords();
        records.Add(hidden, 1f, 0f, 1f);
        records.Add(shown, 1.5f, 77f, 0.4f);

        int written = records.Write(slots);

        Assert.Equal(2, written);
        var data = records.Data;
        int at = FxBucketRecords.Stride;
        var t = slots.World[shown];
        Assert.Equal(new[] { t.Basis.Column0.X, t.Basis.Column1.X, t.Basis.Column2.X, 1f }, data[at..(at + 4)]);
        Assert.Equal(new[] { t.Basis.Column0.Y, t.Basis.Column1.Y, t.Basis.Column2.Y, 2f }, data[(at + 4)..(at + 8)]);
        Assert.Equal(new[] { t.Basis.Column0.Z, t.Basis.Column1.Z, t.Basis.Column2.Z, 3f }, data[(at + 8)..(at + 12)]);
        Assert.Equal(new[] { 0.5f, 0f, -0.5f, 0.5f * 0.4f },
            data[(at + FxBucketRecords.ColorOffset)..(at + FxBucketRecords.ColorOffset + 4)]);
        Assert.Equal(new[] { 42f, 1.5f, 0.75f, 77f },
            data[(at + FxBucketRecords.CustomOffset)..(at + FxBucketRecords.CustomOffset + 4)]);
        Assert.Equal(0f, data[FxBucketRecords.CustomOffset + 2]);
        Assert.Equal(new Aabb(new Vector3(0f, 1f, 2f), new Vector3(2f, 2f, 2f)), records.Bounds);
    }

    [Fact]
    public void OnlyTouchedRecordsAreRewrittenAndUploaded()
    {
        var slots = new FxSlots();
        var records = new FxBucketRecords();
        var ids = new int[5];
        for (int i = 0; i < ids.Length; i++)
        {
            int slot = slots.Allocate();
            slots.Shown[slot] = true;
            ids[i] = records.Add(slot, 1f, i, 1f);
        }
        records.Write(slots);
        records.Uploaded();
        Assert.False(records.HasChanges);

        slots.Spawn[records.SlotOf(ids[1])] = 9f;
        slots.Spawn[records.SlotOf(ids[3])] = 9f;
        slots.Spawn[records.SlotOf(ids[4])] = 9f;
        records.Touch(ids[1]);
        records.Touch(ids[3]);
        records.Touch(ids[3]);

        Assert.Equal(2, records.Write(slots));
        Assert.Equal(1, records.DirtyFrom);
        Assert.Equal(4, records.DirtyTo);
        Assert.Equal(9f, records.Data[3 * FxBucketRecords.Stride + FxBucketRecords.CustomOffset]);
        Assert.Equal(0f, records.Data[4 * FxBucketRecords.Stride + FxBucketRecords.CustomOffset]);
    }

    [Fact]
    public void RemovingARecordRewritesOnlyTheHoleAndShrinksTheDrawnRange()
    {
        var slots = new FxSlots();
        var records = new FxBucketRecords();
        int a = records.Add(slots.Allocate(), 1f, 1f, 1f);
        records.Add(slots.Allocate(), 1f, 2f, 1f);
        records.Add(slots.Allocate(), 1f, 3f, 1f);
        records.Write(slots);
        records.Uploaded();

        records.Remove(a);

        Assert.Equal(1, records.Write(slots));
        Assert.Equal(2, records.Count);
        Assert.Equal((0, 1), (records.DirtyFrom, records.DirtyTo));
        Assert.Equal(3f, records.Data[FxBucketRecords.CustomOffset + 3]);
    }

    [Fact]
    public void GrowingAndShrinkingReallocateTheBuffer()
    {
        var slots = new FxSlots();
        var records = new FxBucketRecords();
        var ids = new List<int>();
        for (int i = 0; i <= FxBucketRecords.InitialCapacity; i++) ids.Add(records.Add(slots.Allocate(), 1f, i, 1f));
        records.Write(slots);
        records.Uploaded();

        Assert.Equal(FxBucketRecords.InitialCapacity * 2, records.Capacity);
        Assert.Equal(records.Capacity * FxBucketRecords.Stride, records.Data.Length);

        for (int i = 0; i < ids.Count - 1; i++) records.Remove(ids[i]);

        Assert.True(records.Reallocated);
        Assert.Equal(FxBucketRecords.InitialCapacity, records.Capacity);
        Assert.Equal(1, records.Count);
        records.Write(slots);
        Assert.Equal((float)FxBucketRecords.InitialCapacity, records.Data[FxBucketRecords.CustomOffset + 3]);
    }

    [Fact]
    public void ShapeKeysBakeOneRowPerChannel()
    {
        var shape = new FxShapeDef
        {
            PosKeys = new[] { new Vector3(1, 2, 3), new Vector3(4, 5, 6) },
            RotKeys = new[] { new Quaternion(0, 0, 0, 1) },
            ScaleKeys = new[] { Vector3.One, Vector3.One * 2f, Vector3.One * 3f },
            PosRate = 15f,
            ScaleRate = 60f,
            WholeFrame = 10f,
        };

        int width = FxShapeBake.Width(shape);
        var texels = FxShapeBake.Texels(shape);

        Assert.Equal(3, width);
        Assert.Equal(width * FxShapeBake.Rows * FxShapeBake.Channels, texels.Length);
        Assert.Equal(new Vector3(2, 1, 3), FxShapeBake.Counts(shape));
        Assert.Equal(new Vector3(15f, FxShapeDef.KeyRateDefault, 60f), FxShapeBake.Rates(shape));
        Assert.Equal(new[] { 4f, 5f, 6f, 0f }, Texel(texels, width, FxShapeBake.PosRow, 1));
        Assert.Equal(new[] { 0f, 0f, 0f, 1f }, Texel(texels, width, FxShapeBake.RotRow, 0));
        Assert.Equal(new[] { 3f, 3f, 3f, 0f }, Texel(texels, width, FxShapeBake.ScaleRow, 2));
    }

    [Fact]
    public void ShapesWithoutKeysBakeAnEmptyTexel()
    {
        var shape = new FxShapeDef();

        Assert.Equal(1, FxShapeBake.Width(shape));
        Assert.Equal(Vector3.Zero, FxShapeBake.Counts(shape));
    }

    [Fact]
    public void AHeightWindowFillsAroundItsCentreWithinTheBudget()
    {
        var window = new FxHeightWindow();
        Assert.True(window.Recentre(10.5f, -3.2f));
        Assert.Equal(FxHeightWindow.Size * FxHeightWindow.Size, window.Pending);
        Assert.Equal(FxHeightWindow.CellOf(10.5f) - FxHeightWindow.Size / 2, window.OriginX);

        int filled = window.Fill(100, (x, z) => x + z);
        Assert.Equal(100, filled);
        Assert.Equal(window.OriginX + window.OriginZ, window.At(window.OriginX, window.OriginZ));

        window.Fill(int.MaxValue, (x, z) => x + z);
        int cx = FxHeightWindow.CellOf(10.5f), cz = FxHeightWindow.CellOf(-3.2f);
        Assert.Equal((cx + cz) * FxHeightWindow.CellSize, window.At(cx, cz));
        Assert.Equal(0, window.Pending);
    }

    [Fact]
    public void AHeightWindowKeepsKnownCellsAndQueuesOnlyTheNewOnes()
    {
        var window = new FxHeightWindow();
        window.Recentre(0f, 0f);
        window.Fill(int.MaxValue, (x, z) => 1f);

        Assert.False(window.Recentre(FxHeightWindow.RecentreSlack * FxHeightWindow.CellSize, 0f));

        float step = (FxHeightWindow.RecentreSlack + 1) * FxHeightWindow.CellSize;
        Assert.True(window.Recentre(step, 0f));
        Assert.Equal((FxHeightWindow.RecentreSlack + 1) * FxHeightWindow.Size, window.Pending);
        Assert.Equal(1f, window.At(window.OriginX, window.OriginZ));
        Assert.Equal(FxHeightWindow.Missing, window.At(window.OriginX + FxHeightWindow.Size - 1, window.OriginZ));
    }

    [Fact]
    public void AHeightWindowMarksCellsWithoutGroundMissing()
    {
        var window = new FxHeightWindow();
        window.Recentre(0f, 0f);
        window.Fill(int.MaxValue, (x, z) => x < 0 ? null : 2f);

        Assert.Equal(FxHeightWindow.Missing, window.At(window.OriginX, window.OriginZ));
        Assert.Equal(2f, window.At(0, 0));

        window.Reset();
        Assert.False(window.Active);
        Assert.Equal(FxHeightWindow.Missing, window.At(0, 0));
    }

    [Theory]
    [InlineData(-1, FxHeightWindow.Size - 1)]
    [InlineData(FxHeightWindow.Size, 0)]
    [InlineData(-FxHeightWindow.Size * 3 - 2, FxHeightWindow.Size - 2)]
    public void WindowCellsWrapIntoTheTexture(int cell, int texel) => Assert.Equal(texel, FxHeightWindow.Wrap(cell));

    [Fact]
    public void TheCapKeepsForcedAndNearestEffects()
    {
        var list = new FxCapList();
        var mine = new Capped { CapForced = true, CapPosition = new Vector3(500f, 0f, 0f) };
        var near = new Capped { CapPosition = new Vector3(2f, 0f, 0f) };
        var mid = new Capped { CapPosition = new Vector3(5f, 0f, 0f) };
        var far = new Capped { CapPosition = new Vector3(9f, 0f, 0f) };
        var hidden = new Capped { CapExcluded = true };
        foreach (var item in new[] { mine, near, mid, far, hidden }) list.Add(item);

        int picked = list.Select(Vector3.Zero, limit: 2, range: 100f);

        Assert.Equal(2, picked);
        Assert.True(mine.Allowed);
        Assert.True(near.Allowed);
        Assert.True(mid.Allowed);
        Assert.False(far.Allowed);
        Assert.False(hidden.Allowed);
    }

    [Fact]
    public void TheCapDropsEffectsOutOfRangeAndForgetsRemovedOnes()
    {
        var list = new FxCapList();
        var a = new Capped { CapPosition = new Vector3(50f, 0f, 0f) };
        var b = new Capped { CapPosition = Vector3.Zero };
        list.Add(a);
        list.Add(b);
        list.Add(b);

        list.Select(Vector3.Zero, limit: 8, range: 10f);
        Assert.False(a.Allowed);
        Assert.True(b.Allowed);

        list.Remove(a);
        Assert.Equal(1, list.Count);
        Assert.Same(b, list[0]);
        Assert.Equal(0, b.CapSlot);
        Assert.Equal(-1, a.CapSlot);
    }

    [Fact]
    public void NearestHandlesMoreRoomThanCandidates()
    {
        var distances = new[] { 9f, 1f, float.PositiveInfinity, 4f };
        var chosen = new bool[distances.Length];

        int picked = FxNearest.Select(distances, limit: 10, maxDistanceSq: 5f, chosen);

        Assert.Equal(2, picked);
        Assert.Equal(new[] { false, true, false, true }, chosen);
    }

    [Fact]
    public void GradesPickTheirParts()
    {
        var def = FxDefinitionParser.Parse(Mixed)!;
        var mesh = def.Parts[0];
        var particles = def.Parts[1];
        var board = def.Parts[2];
        var ground = def.Parts[3];

        Assert.Same(board, def.CorePart);
        Assert.True(def.Shows(mesh, FxGrade.Full));
        Assert.False(def.Shows(mesh, FxGrade.Lite));
        Assert.False(def.Shows(ground, FxGrade.Lite));
        Assert.True(def.Shows(particles, FxGrade.Lite));
        Assert.False(def.Shows(particles, FxGrade.Core));
        Assert.True(def.Shows(board, FxGrade.Core));
        Assert.False(def.Shows(board, FxGrade.Skip));
        Assert.Equal(board.OneShotEnd, def.OneShotLife(FxGrade.Core), 4);
    }

    [Fact]
    public void TheCoreOfABoardlessEffectIsItsFirstParticles()
    {
        var def = FxDefinitionParser.Parse(
            """{"parts":[{"type":"Mesh","meshRef":"m"},{"type":"Particles","tex":["p"]},{"type":"Particles","tex":["q"]}]}""")!;

        Assert.Same(def.Parts[1], def.CorePart);
        Assert.Null(FxDefinitionParser.Parse("""{"parts":[{"type":"Mesh","meshRef":"m"}]}""")!.CorePart);
    }

    [Fact]
    public void BoundsCoverEveryPartAndGrowWithScale()
    {
        var def = FxDefinitionParser.Parse(Mixed)!;
        var box = def.Bounds(1f);

        foreach (var part in def.Parts)
        {
            var partBox = part.Kind == FxPartKind.Particles ? part.ParticleBounds(1f) : part.BillboardBounds(1f);
            if (part.Kind == FxPartKind.Mesh) continue;
            Assert.True(box.Encloses(partBox));
        }
        Assert.True(box.HasPoint(new Vector3(0f, 2f, 0f)));
        Assert.True(def.Radius(2f) > def.Radius(1f));
        Assert.True(def.Radius(1f) > 0f);
    }

    private static float[] Texel(float[] texels, int width, int row, int column)
    {
        int at = (row * width + column) * FxShapeBake.Channels;
        return texels[at..(at + FxShapeBake.Channels)];
    }
}
