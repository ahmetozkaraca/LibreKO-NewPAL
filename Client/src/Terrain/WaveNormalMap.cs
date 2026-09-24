using Godot;

namespace LibreKO;

public sealed class WaveNormalMap
{
    public const int Size = 512;
    public const int Layers = 40;
    public const float AngleJitter = 0.25f;
    private const int HarmonicSpan = 16;
    private const int HarmonicStride = 7;
    private const float GoldenAngle = 2.39996323f;
    private const float ByteHalf = 127.5f;
    private const byte Opaque = 255;
    private const int Channels = 4;

    public readonly float[] Kx = new float[Layers];
    public readonly float[] Ky = new float[Layers];
    public readonly float[] Amp = new float[Layers];
    public readonly float[] Phase = new float[Layers];

    public WaveNormalMap(float[] jitter, float[] phase)
    {
        for (int i = 0; i < Layers; i++)
        {
            int harmonic = 1 + (i * HarmonicStride) % HarmonicSpan;
            float ang = i * GoldenAngle + jitter[i];
            Kx[i] = Mathf.Round(harmonic * Mathf.Cos(ang));
            Ky[i] = Mathf.Round(harmonic * Mathf.Sin(ang));
            Amp[i] = 1f / harmonic;
            Phase[i] = phase[i];
        }
    }

    public byte[] Bake(float strength)
    {
        float ampSum = 0f;
        foreach (var a in Amp) ampSum += a;
        float k = strength / ampSum;

        var cosU = new float[Layers * Size];
        var sinU = new float[Layers * Size];
        var cosV = new float[Layers * Size];
        var sinV = new float[Layers * Size];
        for (int i = 0; i < Layers; i++)
            for (int t = 0; t < Size; t++)
            {
                float f = (float)t / Size;
                float u = Mathf.Tau * Kx[i] * f + Phase[i];
                float v = Mathf.Tau * Ky[i] * f;
                cosU[i * Size + t] = Mathf.Cos(u) * Amp[i];
                sinU[i * Size + t] = Mathf.Sin(u) * Amp[i];
                cosV[i * Size + t] = Mathf.Cos(v);
                sinV[i * Size + t] = Mathf.Sin(v);
            }

        var buf = new byte[Size * Size * Channels];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dhdx = 0f, dhdy = 0f;
                for (int i = 0; i < Layers; i++)
                {
                    float c = cosU[i * Size + x] * cosV[i * Size + y] - sinU[i * Size + x] * sinV[i * Size + y];
                    dhdx += Kx[i] * c;
                    dhdy += Ky[i] * c;
                }
                var n = new Vector3(-dhdx * k, -dhdy * k, 1f).Normalized();
                int o = (y * Size + x) * Channels;
                buf[o] = (byte)(n.X * ByteHalf + ByteHalf);
                buf[o + 1] = (byte)(n.Y * ByteHalf + ByteHalf);
                buf[o + 2] = (byte)(n.Z * ByteHalf + ByteHalf);
                buf[o + 3] = Opaque;
            }
        return buf;
    }
}
