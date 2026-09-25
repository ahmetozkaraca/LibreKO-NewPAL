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
}

public static class CrowdPacking
{
    public const int FloatsPerVec4 = 4;
    public const int FloatsPerEntity = 3 * FloatsPerVec4;
    public const int UintsPerMember = 2;
    public const int FloatsPerInstance = 20;

    public const int PositionIndex = 0;
    public const int YawIndex = 3;
    public const int ScaleIndex = FloatsPerVec4;
    public const int RadiusIndex = ScaleIndex + 1;
    public const int CenterYIndex = ScaleIndex + 2;
    public const int AlphaIndex = ScaleIndex + 3;
    public const int FrameIndex = 2 * FloatsPerVec4;
    public const int NextFrameIndex = FrameIndex + 1;
    public const int FrameBIndex = FrameIndex + 2;
    public const int WeightBIndex = FrameIndex + 3;

    public const int ChannelBits = 8;
    public const uint ChannelMask = (1u << ChannelBits) - 1;
    public const int ShineBits = 3;
    public const int ShineShift = 3 * ChannelBits;
    public const uint ShineMask = (1u << ShineBits) - 1;
    public const int GlowShift = ShineShift + ShineBits;
    public const uint GlowMask = 0xF;
    public const int ShineLevels = 5;
    public const float LookScale = 2f;

    public static void WritePlacement(Span<float> into, int slot, in CrowdPose pose)
    {
        var d = into.Slice(slot * FloatsPerEntity, FrameIndex);
        d[PositionIndex] = pose.Position.X;
        d[PositionIndex + 1] = pose.Position.Y;
        d[PositionIndex + 2] = pose.Position.Z;
        d[YawIndex] = pose.YawRadians;
        d[ScaleIndex] = pose.Scale;
        d[RadiusIndex] = pose.CullRadius;
        d[CenterYIndex] = pose.CullCenterY;
        d[AlphaIndex] = pose.Alpha;
    }

    public static void WriteFrames(Span<float> into, int slot, FramePick a, int frameB, float weightB)
    {
        var d = into.Slice(slot * FloatsPerEntity + FrameIndex, FloatsPerVec4);
        d[FrameIndex - FrameIndex] = a.Frame + a.Blend;
        d[NextFrameIndex - FrameIndex] = a.Next;
        d[FrameBIndex - FrameIndex] = frameB;
        d[WeightBIndex - FrameIndex] = weightB;
    }

    public static void Hide(Span<float> into, int slot) => into[slot * FloatsPerEntity + AlphaIndex] = 0f;

    public static bool Shown(ReadOnlySpan<float> from, int slot) => from[slot * FloatsPerEntity + AlphaIndex] > 0f;

    public static Vector3 PositionOf(ReadOnlySpan<float> from, int slot)
    {
        int at = slot * FloatsPerEntity + PositionIndex;
        return new Vector3(from[at], from[at + 1], from[at + 2]);
    }

    public static float ReachOf(ReadOnlySpan<float> from, int slot)
    {
        int at = slot * FloatsPerEntity;
        return from[at + RadiusIndex] + Math.Abs(from[at + CenterYIndex]);
    }

    public static uint Param(Color tint, int shineLevel, int glowKind) =>
        Channel(tint.R) | Channel(tint.G) << ChannelBits | Channel(tint.B) << (2 * ChannelBits)
        | ((uint)Math.Clamp(shineLevel, 0, ShineLevels - 1) & ShineMask) << ShineShift
        | ((uint)Math.Max(0, glowKind) & GlowMask) << GlowShift;

    public static Transform3D EntityTransform(Vector3 position, float yawRadians, float scale = 1f)
    {
        float c = MathF.Cos(yawRadians) * scale, s = MathF.Sin(yawRadians) * scale;
        return new Transform3D(new Vector3(c, 0f, -s), new Vector3(0f, scale, 0f), new Vector3(s, 0f, c), position);
    }

    private static uint Channel(float value) => (uint)Math.Clamp((int)MathF.Round(value * ChannelMask), 0, (int)ChannelMask);
}
