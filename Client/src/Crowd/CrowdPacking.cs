using System;
using Godot;

namespace LibreKO.Crowd;

public struct CrowdPose
{
    public Vector3 Position;
    public float YawRadians;
    public float Scale;
    public float CullRadius;
    public float CullCenterY;
    public float Alpha;
    public FramePick A;
    public int FrameB;
    public float WeightB;
}

public static class CrowdPacking
{
    public const int FloatsPerEntity = 12;
    public const int UintsPerMember = 2;
    public const int FloatsPerInstance = 20;
    public const int AlphaIndex = 7;

    public const int ChannelBits = 8;
    public const uint ChannelMask = (1u << ChannelBits) - 1;
    public const int ShineShift = 3 * ChannelBits;
    public const uint ShineMask = 0x7;
    public const int GlowShift = 27;
    public const uint GlowMask = 0xF;
    public const int ShineLevels = 5;
    public const float LookScale = 2f;

    public static void WriteEntity(Span<float> into, int slot, in CrowdPose pose)
    {
        var d = into.Slice(slot * FloatsPerEntity, FloatsPerEntity);
        d[0] = pose.Position.X; d[1] = pose.Position.Y; d[2] = pose.Position.Z; d[3] = pose.YawRadians;
        d[4] = pose.Scale; d[5] = pose.CullRadius; d[6] = pose.CullCenterY; d[AlphaIndex] = pose.Alpha;
        d[8] = pose.A.Frame + pose.A.Blend; d[9] = pose.A.Next; d[10] = pose.FrameB; d[11] = pose.WeightB;
    }

    public static void Hide(Span<float> into, int slot) => into[slot * FloatsPerEntity + AlphaIndex] = 0f;

    public static uint Param(Color tint, int shineLevel, int glowKind) =>
        Channel(tint.R) | Channel(tint.G) << ChannelBits | Channel(tint.B) << (2 * ChannelBits)
        | ((uint)Math.Clamp(shineLevel, 0, ShineLevels - 1) & ShineMask) << ShineShift
        | ((uint)Math.Max(0, glowKind) & GlowMask) << GlowShift;

    public static Transform3D EntityTransform(Vector3 position, float yawRadians, float scale) =>
        new(Basis.FromEuler(new Vector3(0f, yawRadians, 0f)).Scaled(new Vector3(scale, scale, scale)), position);

    private static uint Channel(float value) => (uint)Math.Clamp((int)MathF.Round(value * ChannelMask), 0, (int)ChannelMask);
}
