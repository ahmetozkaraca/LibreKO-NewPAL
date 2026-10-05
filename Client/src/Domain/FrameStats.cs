using System;
using System.Collections.Generic;

namespace LibreKO.Domain;

public readonly record struct FrameSummary(
    int Frames,
    double Seconds,
    double AverageFps,
    double MedianMs,
    double P95Ms,
    double P99Ms,
    double WorstMs,
    double OnePercentLowFps,
    int FramesOverBudget);

public sealed class FrameStats
{
    public const double BudgetMs = 1000.0 / 30.0;

    private const double Median = 0.5;
    private const double P95 = 0.95;
    private const double P99 = 0.99;
    private const double SlowestShare = 0.01;

    private readonly List<double> _frameMs = new();

    public int Count => _frameMs.Count;

    public void Add(double frameMs) => _frameMs.Add(frameMs);

    public void Clear() => _frameMs.Clear();

    public FrameSummary Summarize()
    {
        if (_frameMs.Count == 0) return default;
        var sorted = _frameMs.ToArray();
        Array.Sort(sorted);
        double total = 0;
        int overBudget = 0;
        foreach (double ms in sorted)
        {
            total += ms;
            if (ms > BudgetMs) overBudget++;
        }
        int slowCount = Math.Max(1, (int)Math.Ceiling(sorted.Length * SlowestShare));
        double slowTotal = 0;
        for (int i = sorted.Length - slowCount; i < sorted.Length; i++)
            slowTotal += sorted[i];
        return new FrameSummary(
            sorted.Length,
            total / TimeUnits.MsPerSecond,
            sorted.Length * TimeUnits.MsPerSecond / total,
            Percentile(sorted, Median),
            Percentile(sorted, P95),
            Percentile(sorted, P99),
            sorted[^1],
            TimeUnits.MsPerSecond * slowCount / slowTotal,
            overBudget);
    }

    private static double Percentile(double[] sorted, double share)
    {
        int index = (int)Math.Ceiling(share * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }
}

public sealed class Series
{
    private double _sum;

    public int Count { get; private set; }
    public double Max { get; private set; }
    public double Average => Count == 0 ? 0 : _sum / Count;

    public void Add(double value)
    {
        if (Count == 0 || value > Max) Max = value;
        _sum += value;
        Count++;
    }
}

public readonly record struct SectionAverage(int Section, double MsPerFrame, double CallsPerFrame);

public sealed class SectionWindow
{
    private readonly long[] _startTicks;
    private readonly long[] _startCalls;
    private ulong _startFrame;

    public SectionWindow(int sections)
    {
        _startTicks = new long[sections];
        _startCalls = new long[sections];
    }

    public void Begin(ReadOnlySpan<long> ticks, ReadOnlySpan<long> calls, ulong frame)
    {
        ticks.CopyTo(_startTicks);
        calls.CopyTo(_startCalls);
        _startFrame = frame;
    }

    public List<SectionAverage> End(ReadOnlySpan<long> ticks, ReadOnlySpan<long> calls, ulong frame, double ticksPerMs)
    {
        var averages = new List<SectionAverage>();
        double frames = Math.Max(1UL, frame - _startFrame);
        for (int i = 0; i < _startTicks.Length; i++)
        {
            long spent = ticks[i] - _startTicks[i];
            if (spent <= 0) continue;
            averages.Add(new SectionAverage(i, spent / ticksPerMs / frames, (calls[i] - _startCalls[i]) / frames));
        }
        averages.Sort((a, b) => b.MsPerFrame.CompareTo(a.MsPerFrame));
        return averages;
    }
}

public sealed class FrameHistory
{
    private readonly float[] _ring;
    private int _next;

    public FrameHistory(int capacity) => _ring = new float[Math.Max(1, capacity)];

    public int Capacity => _ring.Length;
    public int Count { get; private set; }

    public void Add(float frameMs)
    {
        _ring[_next] = frameMs;
        _next = (_next + 1) % _ring.Length;
        if (Count < _ring.Length) Count++;
    }

    public float CopyOldestFirst(float[] into)
    {
        float peak = 0f;
        int missing = _ring.Length - Count;
        for (int i = 0; i < _ring.Length && i < into.Length; i++)
        {
            float value = i < missing ? 0f : _ring[(_next + i) % _ring.Length];
            into[i] = value;
            if (value > peak) peak = value;
        }
        return peak;
    }
}
