using Godot;

namespace LibreKO;

internal static class FxClock
{
    public const string TimeUniform = "fx_time";
    public const float DefaultCoverageCap = 1.2f;
    public const double RebaseSeconds = 2048.0;

    private static readonly StringName TimeParameter = new(TimeUniform);
    private static readonly StringName CoverageParameter = new("fx_coverage_cap");
    private static bool _registered;

    public static double Now { get; private set; }

    public static double Epoch { get; private set; }

    public static float ShaderTime(double at) => (float)(at - Epoch);

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        RenderingServer.GlobalShaderParameterAdd(TimeParameter, RenderingServer.GlobalShaderParameterType.Float, 0f);
        RenderingServer.GlobalShaderParameterAdd(CoverageParameter, RenderingServer.GlobalShaderParameterType.Float,
            DefaultCoverageCap);
        FxGround.Register();
    }

    public static bool Advance(double delta)
    {
        Register();
        Now += delta;
        bool rebased = FxEpoch.Due(Now, Epoch, RebaseSeconds);
        if (rebased) Epoch = Now;
        RenderingServer.GlobalShaderParameterSet(TimeParameter, ShaderTime(Now));
        return rebased;
    }
}
