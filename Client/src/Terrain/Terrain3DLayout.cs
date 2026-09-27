using System;

namespace LibreKO;

public static class Terrain3DLayout
{
    public const int BaseShift = 27;
    public const int OverlayShift = 22;
    public const int BlendShift = 14;
    public const uint IdMask = 0x1F;
    public const uint BlendMask = 0xFF;
    public const int ColorChannels = 4;
    public const byte NeutralRoughness = 128;
    public const byte FullChannel = 255;

    public readonly record struct Area(int Side, float Cell, float KoMaxX, float KoMinZ)
    {
        public float GodotOriginX => -KoMaxX;
        public float GodotOriginZ => KoMinZ;
        public float KoX(int column) => KoMaxX - column * Cell;
        public float KoZ(int row) => KoMinZ + row * Cell;
    }

    public sealed class ApronField
    {
        public required float[] Heights;
        public required int Size;
        public required float Cell;
        public required float OriginX;
        public required float OriginZ;
        public required float Blend;
        public required int BaseLayer;
        public required int SteepLayer;
        public required float SlopeLow;
        public required float SlopeHigh;

        public float Extent => (Size - 1) * Cell;

        public float Sample(float koX, float koZ)
        {
            float gx = Math.Clamp((koX - OriginX) / Cell, 0f, Size - 1.0001f);
            float gz = Math.Clamp((koZ - OriginZ) / Cell, 0f, Size - 1.0001f);
            int x0 = (int)gx, z0 = (int)gz;
            float fx = gx - x0, fz = gz - z0;
            float a = Heights[z0 * Size + x0] * (1 - fx) + Heights[z0 * Size + x0 + 1] * fx;
            float b = Heights[(z0 + 1) * Size + x0] * (1 - fx) + Heights[(z0 + 1) * Size + x0 + 1] * fx;
            return a * (1 - fz) + b * fz;
        }
    }

    public static uint Control(int baseId, int overlayId, int blend) =>
        ((uint)baseId & IdMask) << BaseShift | ((uint)overlayId & IdMask) << OverlayShift |
        ((uint)Math.Clamp(blend, 0, (int)BlendMask) & BlendMask) << BlendShift;

    public static int BaseOf(uint control) => (int)(control >> BaseShift & IdMask);

    public static int OverlayOf(uint control) => (int)(control >> OverlayShift & IdMask);

    public static int BlendOf(uint control) => (int)(control >> BlendShift & BlendMask);

    public static Area Plan(KoHeightmap hm, ApronField? apron, int regionSize)
    {
        float cell = hm.CellSize;
        if (apron != null)
            return new Area(RoundUp((int)MathF.Round(apron.Extent / cell), regionSize), cell,
                apron.OriginX + apron.Extent, apron.OriginZ);
        return new Area(RoundUp(hm.MapSize, regionSize), cell, hm.WorldExtent, 0f);
    }

    public static int RoundUp(int value, int multiple) => (value + multiple - 1) / multiple * multiple;

    public static bool Inside(KoHeightmap hm, float koX, float koZ, out int column, out int row)
    {
        column = (int)MathF.Round(koX / hm.CellSize);
        row = (int)MathF.Round(koZ / hm.CellSize);
        return column >= 0 && row >= 0 && column < hm.MapSize && row < hm.MapSize;
    }

    public static float HeightAt(KoHeightmap hm, ApronField? apron, float koX, float koZ)
    {
        if (Inside(hm, koX, koZ, out int column, out int row))
            return hm.HeightAt(column, row);
        int n = hm.MapSize;
        float edge = hm.HeightAt(Math.Clamp(column, 0, n - 1), Math.Clamp(row, 0, n - 1));
        if (apron == null) return edge;
        float extent = hm.WorldExtent;
        float dx = MathF.Max(MathF.Max(-koX, koX - extent), 0f);
        float dz = MathF.Max(MathF.Max(-koZ, koZ - extent), 0f);
        float t = apron.Blend > 0f ? SmoothStep(MathF.Sqrt(dx * dx + dz * dz) / apron.Blend) : 1f;
        return edge + (apron.Sample(koX, koZ) - edge) * t;
    }

    public static float[] Heights(KoHeightmap hm, ApronField? apron, Area area)
    {
        var result = new float[area.Side * area.Side];
        for (int j = 0; j < area.Side; j++)
        {
            float koZ = area.KoZ(j);
            for (int i = 0; i < area.Side; i++)
                result[j * area.Side + i] = HeightAt(hm, apron, area.KoX(i), koZ);
        }
        return result;
    }

    public static uint[] Controls(KoHeightmap hm, uint[] control, ApronField? apron, float[] heights, Area area)
    {
        var result = new uint[area.Side * area.Side];
        int n = hm.MapSize;
        for (int j = 0; j < area.Side; j++)
        {
            float koZ = area.KoZ(j);
            for (int i = 0; i < area.Side; i++)
            {
                bool inside = Inside(hm, area.KoX(i), koZ, out int c, out int r);
                if (inside || apron == null)
                {
                    result[j * area.Side + i] = control[Math.Clamp(r, 0, n - 1) * n + Math.Clamp(c, 0, n - 1)];
                    continue;
                }
                float slope = SlopeAt(heights, area.Side, i, j, area.Cell);
                int blend = (int)MathF.Round(SmoothStep((slope - apron.SlopeLow) / (apron.SlopeHigh - apron.SlopeLow)) * BlendMask);
                result[j * area.Side + i] = Control(apron.BaseLayer, apron.SteepLayer, blend);
            }
        }
        return result;
    }

    public static float SlopeAt(float[] heights, int side, int i, int j, float cell)
    {
        int i0 = Math.Max(i - 1, 0), i1 = Math.Min(i + 1, side - 1);
        int j0 = Math.Max(j - 1, 0), j1 = Math.Min(j + 1, side - 1);
        float dx = (heights[j * side + i1] - heights[j * side + i0]) / ((i1 - i0) * cell);
        float dz = (heights[j1 * side + i] - heights[j0 * side + i]) / ((j1 - j0) * cell);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    public static byte[] Colors(KoHeightmap hm, byte[]? colors, Area area)
    {
        var result = new byte[area.Side * area.Side * ColorChannels];
        for (int j = 0; j < area.Side; j++)
        {
            float koZ = area.KoZ(j);
            for (int i = 0; i < area.Side; i++)
            {
                int o = (j * area.Side + i) * ColorChannels;
                if (colors != null && Inside(hm, area.KoX(i), koZ, out int c, out int r))
                {
                    Buffer.BlockCopy(colors, (r * hm.MapSize + c) * ColorChannels, result, o, ColorChannels);
                    continue;
                }
                result[o] = result[o + 1] = result[o + 2] = FullChannel;
                result[o + 3] = NeutralRoughness;
            }
        }
        return result;
    }

    public static float[] MinPool(float[] heights, int n, int factor, out int pooledSize)
    {
        pooledSize = (n - 1) / factor + 1;
        var pooled = new float[pooledSize * pooledSize];
        for (int pz = 0; pz < pooledSize; pz++)
            for (int px = 0; px < pooledSize; px++)
            {
                float low = float.MaxValue;
                for (int z = Math.Max(pz * factor - factor / 2, 0); z <= Math.Min(pz * factor + factor / 2, n - 1); z++)
                    for (int x = Math.Max(px * factor - factor / 2, 0); x <= Math.Min(px * factor + factor / 2, n - 1); x++)
                        low = MathF.Min(low, heights[z * n + x]);
                pooled[pz * pooledSize + px] = low;
            }
        return pooled;
    }

    private static float SmoothStep(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
