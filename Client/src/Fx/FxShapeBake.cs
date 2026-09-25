using Godot;

namespace LibreKO;

public static class FxShapeBake
{
    public const int PosRow = 0;
    public const int RotRow = 1;
    public const int ScaleRow = 2;
    public const int Rows = 3;
    public const int Channels = 4;

    public static int Width(FxShapeDef shape) =>
        Mathf.Max(1, Mathf.Max(shape.PosKeys?.Length ?? 0,
            Mathf.Max(shape.RotKeys?.Length ?? 0, shape.ScaleKeys?.Length ?? 0)));

    public static Vector3 Counts(FxShapeDef shape) =>
        new(shape.PosKeys?.Length ?? 0, shape.RotKeys?.Length ?? 0, shape.ScaleKeys?.Length ?? 0);

    public static Vector3 Rates(FxShapeDef shape) => new(shape.PosRate, shape.RotRate, shape.ScaleRate);

    public static float[] Texels(FxShapeDef shape)
    {
        int width = Width(shape);
        var texels = new float[width * Rows * Channels];
        if (shape.PosKeys is { } pos)
            for (int i = 0; i < pos.Length; i++) Put(texels, width, PosRow, i, pos[i].X, pos[i].Y, pos[i].Z, 0f);
        if (shape.RotKeys is { } rot)
            for (int i = 0; i < rot.Length; i++) Put(texels, width, RotRow, i, rot[i].X, rot[i].Y, rot[i].Z, rot[i].W);
        if (shape.ScaleKeys is { } scale)
            for (int i = 0; i < scale.Length; i++) Put(texels, width, ScaleRow, i, scale[i].X, scale[i].Y, scale[i].Z, 0f);
        return texels;
    }

    private static void Put(float[] texels, int width, int row, int column, float x, float y, float z, float w)
    {
        int at = (row * width + column) * Channels;
        texels[at] = x;
        texels[at + 1] = y;
        texels[at + 2] = z;
        texels[at + 3] = w;
    }
}
