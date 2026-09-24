using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class FxSystem : Node
{
    public const float FarTickStep = 1f / 12f;
    public const double DetailInterval = 0.2;
    private const int TickOrder = 100;
    private const float NearDistance = 45f;
    private const float FarDistance = 50f;
    private const int WarmFrames = 3;
    private const double MsPerSecond = 1000.0;

    private static FxSystem? _instance;
    private static Viewport? _mainViewport;
    private static float _targetFrameSeconds = FxAutoDegrade.FrameBudgetSeconds;
    private static readonly List<(Node Node, int Frames)> Warming = new();

    private Node? _scene;

    internal static readonly FxBudget Budget = new();
    internal static readonly FxTickList<FxInstance> Roots = new();
    internal static readonly FxTickList<FxWeaponGlow> Glows = new();

    internal static Node3D? LocalBody { get; set; }
    internal static Vector3 CameraPosition { get; private set; }
    internal static bool HasCamera { get; private set; }

    public static void Ensure()
    {
        if (_instance != null && IsInstanceValid(_instance)) return;
        if (Engine.GetMainLoop() is not SceneTree tree) return;
        FxClock.Register();
        _instance = new FxSystem { Name = nameof(FxSystem), ProcessPriority = TickOrder };
        tree.Root.CallDeferred(Node.MethodName.AddChild, _instance);
    }

    internal static double DetailJitter() => GD.Randf() * DetailInterval;

    internal static bool InMainView(Node node) => _mainViewport == null || node.GetViewport() == _mainViewport;

    internal static bool Near(Node3D node, bool wasNear)
    {
        if (!HasCamera || !InMainView(node)) return true;
        float limit = wasNear ? FarDistance : NearDistance;
        return node.GlobalPosition.DistanceSquaredTo(CameraPosition) <= limit * limit;
    }

    public static void SetCharacterDetail(Node body, bool near)
    {
        if (body is FxWeaponGlow glow) glow.SetDetail(near);
        else if (body is ItemShineDriver shine) shine.SetDetail(near);
        else if (body is WeaponTrail trail) trail.SetDetail(near);
        else if (body is ItemShineLight light) light.SetDetail(near);
        foreach (var child in body.GetChildren())
            if (child is not FxInstance) SetCharacterDetail(child, near);
    }

    internal static void Warm(FxInstance root) => Warming.Add((root, WarmFrames));

    internal static void Warm(Node3D holder) => Warming.Add((holder, WarmFrames + 1));

    internal static void Stop()
    {
        foreach (var (node, _) in Warming)
            if (IsInstanceValid(node)) node.QueueFree();
        Warming.Clear();
        Roots.Clear();
        Glows.Clear();
    }

    public override void _EnterTree()
    {
        _mainViewport = GetViewport();
        Config.GraphicsChanged += Retarget;
        Retarget();
    }

    public override void _ExitTree() => Config.GraphicsChanged -= Retarget;

    private static void Retarget() =>
        _targetFrameSeconds = (float)(ResolutionGovernor.BudgetMs(
            Config.FpsValue(Config.FpsLimit),
            DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen()),
            Config.VSync) / ResolutionGovernor.GpuShareOfFrame / MsPerSecond);

    public override void _Process(double delta)
    {
        if (Fx.ShuttingDown) return;
        FxClock.Advance(delta);
        var camera = GetViewport().GetCamera3D();
        HasCamera = camera != null;
        if (camera != null) CameraPosition = camera.GlobalPosition;
        var scene = GetTree().CurrentScene;
        if (scene != _scene)
        {
            _scene = scene;
            Budget.Suspend();
        }
        Budget.BeginFrame((float)delta, _targetFrameSeconds);
        double now = FxClock.Now;

        int roots = Roots.Count;
        for (int i = 0; i < roots; i++) Roots[i]?.Tick(now);
        Roots.Compact();

        int glows = Glows.Count;
        for (int i = 0; i < glows; i++) Glows[i]?.Tick(now);
        Glows.Compact();

        WeaponTrail.TickAll(now);
        ItemShineDriver.TickAll(now);
        ItemShineLight.TickAll(now);
        FxLampLight.TickAll(now);
        TickWarming();
    }

    private static void TickWarming()
    {
        for (int i = Warming.Count - 1; i >= 0; i--)
        {
            var (node, frames) = Warming[i];
            if (frames > 1 && IsInstanceValid(node))
            {
                Warming[i] = (node, frames - 1);
                continue;
            }
            Warming.RemoveAt(i);
            if (!IsInstanceValid(node)) continue;
            if (node is FxInstance root) Fx.Release(root);
            else node.QueueFree();
        }
    }
}
