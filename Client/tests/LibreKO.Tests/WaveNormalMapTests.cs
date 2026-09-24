using System;
using Godot;
using Xunit;

namespace LibreKO.Tests;

public class WaveNormalMapTests
{
    private const float Strength = 2.2f;
    private const int Samples = 200;

    private static void AssertEncodes(byte actual, float component)
    {
        int expected = (int)(component * 127.5f + 127.5f);
        Assert.InRange((int)actual, expected - 1, expected + 1);
    }

    [Fact]
    public void TheSeparableBakeMatchesTheDirectSum()
    {
        var rng = new Random(7);
        var jitter = new float[WaveNormalMap.Layers];
        var phase = new float[WaveNormalMap.Layers];
        for (int i = 0; i < WaveNormalMap.Layers; i++)
        {
            jitter[i] = (float)((rng.NextDouble() * 2 - 1) * WaveNormalMap.AngleJitter);
            phase[i] = (float)(rng.NextDouble() * Math.Tau);
        }
        var map = new WaveNormalMap(jitter, phase);

        var baked = map.Bake(Strength);

        float ampSum = 0f;
        foreach (var a in map.Amp) ampSum += a;
        float k = Strength / ampSum;
        for (int sample = 0; sample < Samples; sample++)
        {
            int x = rng.Next(WaveNormalMap.Size), y = rng.Next(WaveNormalMap.Size);
            float u = (float)x / WaveNormalMap.Size, v = (float)y / WaveNormalMap.Size;
            float dhdx = 0f, dhdy = 0f;
            for (int i = 0; i < WaveNormalMap.Layers; i++)
            {
                float c = Mathf.Cos(Mathf.Tau * (map.Kx[i] * u + map.Ky[i] * v) + map.Phase[i]) * map.Amp[i];
                dhdx += map.Kx[i] * c;
                dhdy += map.Ky[i] * c;
            }
            var n = new Vector3(-dhdx * k, -dhdy * k, 1f).Normalized();
            int o = (y * WaveNormalMap.Size + x) * 4;
            AssertEncodes(baked[o], n.X);
            AssertEncodes(baked[o + 1], n.Y);
            AssertEncodes(baked[o + 2], n.Z);
            Assert.Equal(255, baked[o + 3]);
        }
    }
}
