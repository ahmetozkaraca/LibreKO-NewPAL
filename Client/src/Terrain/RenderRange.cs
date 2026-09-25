using System;

namespace LibreKO;

public readonly record struct FogShape(float Begin, float End, float Curve);

public readonly record struct LodRange(bool Visible, float Begin, float End, float EndMargin);

public static class RenderRange
{
    public const float TerrainFull = 900f;
    public const float Hysteresis = 30f;
    public const float FarPad = 20f;
    public const float MinFogEnd = 60f;
    public const float ClearFogBeginFraction = 0.45f;
    public const float ClearFogCurve = 1.5f;
    public const float HazeFogCurve = 0.7f;
    public const float HazeFogEnd = 700f;

    public static readonly float ChunkReach =
        TerrainMesher.ChunkCells * KoHeightmap.KoCellSize * MathF.Sqrt(0.5f);

    public static float Terrain(float viewDistance) => TerrainFull * viewDistance;

    public static float FogEnd(float terrainRange) =>
        MathF.Max(MinFogEnd, terrainRange - Hysteresis - ChunkReach);

    public static float CameraFar(float terrainRange) => terrainRange + Hysteresis + ChunkReach + FarPad;

    public static FogShape Fog(float fogEnd, float haze)
    {
        float h = Math.Clamp(haze, 0f, 1f);
        float end = fogEnd + (MathF.Min(fogEnd, HazeFogEnd) - fogEnd) * h;
        float begin = end * ClearFogBeginFraction * (1f - h);
        float curve = ClearFogCurve + (HazeFogCurve - ClearFogCurve) * h;
        return new FogShape(begin, end, curve);
    }

    public static LodRange Lod(float[] starts, int level, float renderDistance, float detail = 1f)
    {
        float begin = starts[level] * detail;
        if (level > 0 && begin >= renderDistance) return new LodRange(false, 0f, 0f, 0f);
        bool last = level + 1 >= starts.Length || starts[level + 1] * detail >= renderDistance;
        return last
            ? new LodRange(true, begin, renderDistance, Hysteresis)
            : new LodRange(true, begin, starts[level + 1] * detail, 0f);
    }
}
