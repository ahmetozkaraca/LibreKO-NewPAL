using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LibreKO.Crowd;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class CrowdPackingTests
{
    [Fact]
    public void AnEntityPacksIntoItsOwnSlot()
    {
        var data = new float[CrowdPacking.FloatsPerEntity * 2];
        var pose = new CrowdPose
        {
            Position = new Vector3(1, 2, 3), YawRadians = 0.5f, Scale = 1.5f, CullRadius = 2f, CullCenterY = 0.9f,
            Alpha = 0.4f,
        };

        CrowdPacking.WritePlacement(data, 1, pose);
        CrowdPacking.WriteFrames(data, 1, new FramePick(10, 11, 0.25f), 40, 0.3f);

        Assert.All(data.Take(CrowdPacking.FloatsPerEntity), v => Assert.Equal(0f, v));
        Assert.Equal(new[] { 1f, 2f, 3f, 0.5f, 1.5f, 2f, 0.9f, 0.4f, 10.25f, 11f, 40f, 0.3f },
                     data.Skip(CrowdPacking.FloatsPerEntity).ToArray());
        CrowdPacking.Hide(data, 1);
        Assert.Equal(0f, data[CrowdPacking.FloatsPerEntity + CrowdPacking.AlphaIndex]);
    }

    [Fact]
    public void TheMemberParameterCarriesTintShineAndGlow()
    {
        uint param = CrowdPacking.Param(new Color(1f, 0.5f, 0f), shineLevel: 3, glowKind: 2);

        Assert.Equal(255u, param & CrowdPacking.ChannelMask);
        Assert.Equal(128u, (param >> CrowdPacking.ChannelBits) & CrowdPacking.ChannelMask);
        Assert.Equal(0u, (param >> (2 * CrowdPacking.ChannelBits)) & CrowdPacking.ChannelMask);
        Assert.Equal(3u, (param >> CrowdPacking.ShineShift) & CrowdPacking.ShineMask);
        Assert.Equal(2u, (param >> CrowdPacking.GlowShift) & CrowdPacking.GlowMask);
    }

    [Fact]
    public void ShineLevelsAreClampedToTheShaderTable()
    {
        uint param = CrowdPacking.Param(Colors.White, shineLevel: 9, glowKind: 0);

        Assert.Equal((uint)(CrowdPacking.ShineLevels - 1), (param >> CrowdPacking.ShineShift) & CrowdPacking.ShineMask);
    }

    [Fact]
    public void TheEntityTransformMatchesTheCullShaderRows()
    {
        const float yaw = 0.7f, scale = 1.3f;
        var position = new Vector3(4, 5, 6);

        var t = CrowdPacking.EntityTransform(position, yaw, scale);

        float c = MathF.Cos(yaw) * scale, s = MathF.Sin(yaw) * scale;
        var rows = new float[BonePose.FloatsPerMatrix];
        BonePose.Write(t, rows);
        var expected = new[] { c, 0f, s, 4f, 0f, scale, 0f, 5f, -s, 0f, c, 6f };
        for (int i = 0; i < rows.Length; i++) Assert.Equal(expected[i], rows[i], 4);
    }

    [Fact]
    public void TheCullShadersAreGeneratedWithoutPlaceholders()
    {
        string place = CrowdCull.PlaceSource();
        string gather = CrowdCull.GatherSource();

        Assert.DoesNotContain("{{", place);
        Assert.DoesNotContain("{{", gather);
        Assert.Contains($"local_size_x = {CrowdCull.GroupSize}", place);
        Assert.Contains($"local_size_x = {CrowdCull.GroupSize}", gather);
        Assert.Contains($">> {CrowdPacking.GlowShift}u", gather);
    }

    [Fact]
    public void PushConstantBlocksMatchTheirDeclaredSizes()
    {
        Assert.Equal(CrowdCull.Vec4Bytes, CrowdCull.PlacePushBytes);
        Assert.Equal(3 * CrowdCull.Vec4Bytes + 4 * sizeof(uint), CrowdCull.GatherPushBytes);
        Assert.Equal((CrowdCull.ViewPlanes + 1) * CrowdCull.Vec4Bytes, CrowdCull.ViewBytes);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(64, 1)]
    [InlineData(65, 2)]
    [InlineData(2000, 32)]
    public void EveryMemberGetsAThreadAndAnEmptyBucketStillClearsItsCount(int count, int groups)
    {
        Assert.Equal(groups, CrowdCull.Groups(count));
    }

    [Fact]
    public void FramesCanBeRefreshedWithoutTouchingThePlacement()
    {
        var data = new float[CrowdPacking.FloatsPerEntity];
        CrowdPacking.WritePlacement(data, 0, new CrowdPose { Position = new Vector3(7, 8, 9), Alpha = 1f });

        CrowdPacking.WriteFrames(data, 0, new FramePick(3, 4, 0.5f), 9, 0.25f);

        Assert.Equal(new Vector3(7, 8, 9), CrowdPacking.PositionOf(data, 0));
        Assert.Equal(new[] { 3.5f, 4f, 9f, 0.25f }, data.Skip(CrowdPacking.FrameIndex).ToArray());
    }

    [Fact]
    public void BoundsReadBackThePackedPositionAndReach()
    {
        var data = new float[CrowdPacking.FloatsPerEntity * 2];
        CrowdPacking.WritePlacement(data, 1, new CrowdPose
        {
            Position = new Vector3(4, 5, 6), CullRadius = 1.5f, CullCenterY = 0.8f, Alpha = 1f,
        });

        Assert.True(CrowdPacking.Shown(data, 1));
        Assert.False(CrowdPacking.Shown(data, 0));
        Assert.Equal(new Vector3(4, 5, 6), CrowdPacking.PositionOf(data, 1));
        Assert.Equal(2.3f, CrowdPacking.ReachOf(data, 1), 4);
    }
}
