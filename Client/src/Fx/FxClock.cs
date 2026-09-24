using Godot;

namespace LibreKO;

internal static class FxClock
{
    public const string TimeUniform = "fx_time";

    private static readonly StringName TimeParameter = new(TimeUniform);
    private static bool _registered;
    private static QuadMesh? _quad;

    public static double Now { get; private set; }

    public static QuadMesh Quad => _quad ??= new QuadMesh { Size = Vector2.One };

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        RenderingServer.GlobalShaderParameterAdd(TimeParameter, RenderingServer.GlobalShaderParameterType.Float, 0f);
    }

    public static void Advance(double delta)
    {
        Register();
        Now += delta;
        RenderingServer.GlobalShaderParameterSet(TimeParameter, (float)Now);
    }
}
