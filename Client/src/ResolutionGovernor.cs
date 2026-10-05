using System;

namespace LibreKO;

public sealed class ResolutionGovernor
{
    public const float MinScale = 0.5f;
    public const float Step = 0.05f;
    public const double WindowSeconds = 1.0;
    public const double SampleSeconds = 0.1;
    public const double CooldownSeconds = 2.0;
    public const double OverBudget = 1.0;
    public const double UnderBudget = 0.72;
    public const int CalmWindowsToRaise = 3;
    public const double GpuShareOfFrame = 0.85;
    public const double FallbackTargetFps = 60.0;
    private const float ScaleEpsilon = 0.001f;

    private float _max = 1f;
    private double _windowStart;
    private double _sum;
    private int _count;
    private double _lastChange = double.NegativeInfinity;
    private int _calmWindows;
    private double _nextSampleAt = double.NegativeInfinity;

    public float Scale { get; private set; } = 1f;

    public static double BudgetMs(int fpsCap, double refreshHz, bool vsync) =>
        FrameMs(fpsCap, refreshHz, vsync) * GpuShareOfFrame;

    public static double FrameMs(int fpsCap, double refreshHz, bool vsync)
    {
        double target = fpsCap > 0 ? fpsCap : FallbackTargetFps;
        if (vsync && refreshHz > 0) target = fpsCap > 0 ? Math.Min(fpsCap, refreshHz) : refreshHz;
        return TimeUnits.MsPerSecond / target;
    }

    public void Reset(float maxScale, double now)
    {
        _max = Math.Clamp(maxScale, MinScale, Config.RenderScaleMax);
        Scale = _max;
        _sum = 0;
        _count = 0;
        _calmWindows = 0;
        _lastChange = now;
    }

    public bool SampleDue(double now)
    {
        if (now < _nextSampleAt) return false;
        _nextSampleAt = now + SampleSeconds;
        return true;
    }

    public bool Sample(double gpuMs, double budgetMs, double now)
    {
        if (gpuMs <= 0 || budgetMs <= 0) return false;
        if (_count == 0) _windowStart = now;
        _sum += gpuMs;
        _count++;
        if (now - _windowStart < WindowSeconds) return false;

        double average = _sum / _count;
        _sum = 0;
        _count = 0;
        if (now - _lastChange < CooldownSeconds) return false;

        float next = Scale;
        if (average > budgetMs * OverBudget)
        {
            _calmWindows = 0;
            float wanted = Scale * (float)Math.Sqrt(budgetMs / average);
            next = Math.Max(MinScale, Math.Min(Scale - Step, Quantize(wanted)));
        }
        else if (average < budgetMs * UnderBudget)
        {
            if (++_calmWindows >= CalmWindowsToRaise)
            {
                _calmWindows = 0;
                next = Math.Min(_max, Scale + Step);
            }
        }
        else
        {
            _calmWindows = 0;
        }

        if (Math.Abs(next - Scale) < ScaleEpsilon) return false;
        Scale = next;
        _lastChange = now;
        return true;
    }

    private static float Quantize(float scale) => MathF.Floor(scale / Step + ScaleEpsilon) * Step;
}
