using System;
using System.IO;
using Godot;
using LibreKO.Crowd;
using Xunit;

namespace LibreKO.Tests;

public class CrowdPoseTests
{
    private const float Eps = 1e-4f;

    private static readonly Quaternion QuarterTurnY = new(Vector3.Up, Mathf.Pi / 2f);
    private static readonly Quaternion QuarterTurnZ = new(Vector3.Back, Mathf.Pi / 2f);

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(expected.DistanceTo(actual) < Eps, $"expected {expected} got {actual}");

    private static void Near(Transform3D expected, Transform3D actual)
    {
        Near(expected.Origin, actual.Origin);
        Near(expected.Basis.X, actual.Basis.X);
        Near(expected.Basis.Y, actual.Basis.Y);
        Near(expected.Basis.Z, actual.Basis.Z);
    }

    [Fact]
    public void ParentsComeBeforeTheirChildrenWhateverTheIndexOrder()
    {
        int[] parents = { 2, -1, 1 };

        var order = BonePose.ParentsFirst(parents);

        Assert.Equal(new[] { 1, 2, 0 }, order);
    }

    [Fact]
    public void AChainComposesToTheKnownWorldPose()
    {
        int[] parents = { -1, 0, 1 };
        var locals = new[]
        {
            BonePose.Local(new Vector3(0, 1, 0), QuarterTurnY, Vector3.One),
            BonePose.Local(new Vector3(1, 0, 0), QuarterTurnZ, Vector3.One),
            BonePose.Local(new Vector3(0, 2, 0), Quaternion.Identity, Vector3.One),
        };
        var globals = new Transform3D[3];

        BonePose.Compose(BonePose.ParentsFirst(parents), parents, locals, globals);

        Near(new Vector3(0, 1, 0), globals[0].Origin);
        Near(new Vector3(0, 1, -1), globals[1].Origin);
        Near(new Vector3(0, 1, 1), globals[2].Origin);
        Near(new Vector3(0, 0, 1), globals[2].Basis * Vector3.Up);
        Near(new Vector3(0, 0, -1), globals[0].Basis * Vector3.Right);
    }

    [Fact]
    public void BoneScaleActsAlongTheBonesOwnAxes()
    {
        var local = BonePose.Local(Vector3.Zero, QuarterTurnZ, new Vector3(2, 1, 1));

        Near(new Vector3(0, 2, 0), local * Vector3.Right);
    }

    [Fact]
    public void SkinningAtTheRestPoseLeavesVerticesInPlace()
    {
        var rest = BonePose.Local(new Vector3(0.3f, 1.2f, -0.1f), QuarterTurnY, Vector3.One);
        var inverseBind = rest.AffineInverse();
        var vertex = new Vector3(0.5f, 1.5f, 0.2f);

        Near(vertex, rest * inverseBind * vertex);
    }

    [Fact]
    public void MatrixRowsRoundTrip()
    {
        var t = BonePose.Local(new Vector3(1, 2, 3), QuarterTurnY * QuarterTurnZ, new Vector3(1, 2, 3));
        var rows = new float[BonePose.FloatsPerMatrix];

        BonePose.Write(t, rows);

        Near(t, BonePose.Read(rows));
        Assert.Equal(t.Origin.X, rows[3]);
        Assert.Equal(t.Origin.Y, rows[7]);
        Assert.Equal(t.Origin.Z, rows[11]);
    }

    private static BakedModel TwoClipModel()
    {
        var clips = new[] { new BakedClip("idle", 0, BakedModel.FramesFor(1.0)), new BakedClip("hit", 31, BakedModel.FramesFor(0.5)) };
        int frames = clips[1].First + clips[1].Frames;
        var globals = new float[frames * 2 * BonePose.FloatsPerMatrix];
        for (int f = 0; f < frames; f++)
            for (int b = 0; b < 2; b++)
                BonePose.Write(new Transform3D(Basis.Identity, new Vector3(f, b, 0)),
                               globals.AsSpan((f * 2 + b) * BonePose.FloatsPerMatrix, BonePose.FloatsPerMatrix));
        return new BakedModel(new[] { "Hips", "Head" }, new[] { -1, 0 }, clips, globals);
    }

    [Fact]
    public void ClipsGetOneFrameAtEachThirtiethOfASecondIncludingTheEnd()
    {
        Assert.Equal(31, BakedModel.FramesFor(1.0));
        Assert.Equal(1, BakedModel.FramesFor(0.0));
        Assert.Equal(31 + 16, TwoClipModel().FrameCount);
    }

    [Fact]
    public void PickingInterpolatesBetweenNeighbouringFrames()
    {
        var model = TwoClipModel();

        var pick = model.Pick(0, 0.05, 1.0, loops: true);

        Assert.Equal(1, pick.Frame);
        Assert.Equal(2, pick.Next);
        Assert.Equal(0.5f, pick.Blend, 3);
    }

    [Fact]
    public void LoopingClipsWrapAndOneShotsHoldTheirLastFrame()
    {
        var model = TwoClipModel();

        Assert.Equal(model.Pick(0, 0.25, 1.0, loops: true).Frame, model.Pick(0, 1.25, 1.0, loops: true).Frame);
        var held = model.Pick(1, 3.0, 0.5, loops: false);
        Assert.Equal(31 + 15, held.Frame);
        Assert.Equal(held.Frame, held.Next);
        Assert.Equal(0f, held.Blend);
    }

    [Fact]
    public void BoneQueriesReadTheBakedFrame()
    {
        var model = TwoClipModel();

        Near(new Vector3(40, 1, 0), model.BoneGlobal(40, model.BoneIndex("Head")).Origin);
        Assert.Equal(-1, model.BoneIndex("Tail"));
        Assert.Equal(1, model.ClipIndex("hit"));
    }

    [Fact]
    public void TheDiskCacheRoundTripsAndRejectsAStaleKey()
    {
        var model = TwoClipModel();
        using var stream = new MemoryStream();
        model.Write(stream, key: 7);

        stream.Position = 0;
        var back = BakedModel.Read(stream, key: 7);
        stream.Position = 0;
        var stale = BakedModel.Read(stream, key: 8);

        Assert.NotNull(back);
        Assert.Equal(model.Globals, back!.Globals);
        Assert.Equal(model.BoneNames, back.BoneNames);
        Assert.Equal(model.Clips, back.Clips);
        Assert.Null(stale);
    }

    [Fact]
    public void ATruncatedCacheFileIsIgnored()
    {
        var model = TwoClipModel();
        using var stream = new MemoryStream();
        model.Write(stream, key: 7);
        var truncated = new MemoryStream(stream.ToArray().AsSpan(0, (int)stream.Length / 2).ToArray());

        Assert.Null(BakedModel.Read(truncated, key: 7));
    }
}
