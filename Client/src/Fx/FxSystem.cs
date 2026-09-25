using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class FxSystem : Node
{
    public const float FarTickStep = 1f / 12f;
    public const double DetailInterval = 0.2;
    public const int PersistentPerCharacter = 4;
    public const float PersistentRange = 60f;
    private const int TickOrder = 100;
    private const float NearDistance = 45f;
    private const float FarDistance = 50f;
    private const int WarmFrames = 3;
    private const double MsPerSecond = 1000.0;
    private const int CharacterPruneAbove = 4096;

    private static FxSystem? _instance;
    private static Viewport? _mainViewport;
    private static float _targetFrameSeconds = 1f / (float)ResolutionGovernor.FallbackTargetFps;
    private static readonly List<(Node Node, int Frames)> Warming = new();
    private static readonly HashSet<Node> CharacterBodies = new(ReferenceEqualityComparer.Instance);
    private static int _degradeLevel;
    private static double _nextCap;

    private Node? _scene;

    internal static readonly FxBudget Budget = new();
    internal static readonly FxTickList<FxInstance> Roots = new();
    internal static readonly FxCapList Capped = new();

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

    internal static bool Near(Node3D node, bool wasNear) =>
        !InMainView(node) || NearPoint(node.GlobalPosition, wasNear);

    internal static bool NearPoint(Vector3 at, bool wasNear)
    {
        if (!HasCamera) return true;
        float limit = wasNear ? FarDistance : NearDistance;
        return at.DistanceSquaredTo(CameraPosition) <= limit * limit;
    }

    internal static bool IsCharacterBody(Node node) => CharacterBodies.Contains(node);

    internal static float DensityFor(FxAudience audience, bool budgeted) =>
        CrowdSettings.ParticleDensity * (budgeted ? Budget.Density(audience) : 1f);

    public static void SetCharacterDetail(Node body, bool near)
    {
        if (CharacterBodies.Count > CharacterPruneAbove) CharacterBodies.RemoveWhere(n => !IsInstanceValid(n));
        CharacterBodies.Add(body);
        Detail(body, near);
    }

    private static void Detail(Node node, bool near)
    {
        if (node is FxWeaponGlow glow) glow.SetDetail(near);
        else if (node is ItemShineDriver shine) shine.SetDetail(near);
        else if (node is WeaponTrail trail) trail.SetDetail(near);
        else if (node is ItemShineLight light) light.SetDetail(near);
        foreach (var child in node.GetChildren())
            if (child is not FxInstance) Detail(child, near);
    }

    internal static void Warm(FxInstance root) => Warming.Add((root, WarmFrames));

    internal static void Warm(Node3D holder) => Warming.Add((holder, WarmFrames + 1));

    internal static void Stop()
    {
        foreach (var (node, _) in Warming)
            if (IsInstanceValid(node)) node.QueueFree();
        Warming.Clear();
        Roots.Clear();
        Capped.Clear();
    }

    public override void _EnterTree()
    {
        _mainViewport = GetViewport();
        Config.GraphicsChanged += Retarget;
        CrowdSettings.Changed += RefreshDensities;
        Retarget();
    }

    public override void _ExitTree()
    {
        Config.GraphicsChanged -= Retarget;
        CrowdSettings.Changed -= RefreshDensities;
        FxRenderer.Clear();
    }

    private static void Retarget() =>
        _targetFrameSeconds = (float)(ResolutionGovernor.BudgetMs(
            Config.FpsValue(Config.FpsLimit),
            DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen()),
            Config.VSync) / ResolutionGovernor.GpuShareOfFrame / MsPerSecond);

    private static void RefreshDensities()
    {
        for (int i = 0; i < Roots.Count; i++) Roots[i]?.RefreshDensity();
    }

    public override void _Process(double delta)
    {
        if (Fx.ShuttingDown) return;
        FxClock.Advance(delta);
        FxFollow.BeginFrame();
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
        if (Budget.DegradeLevel != _degradeLevel)
        {
            _degradeLevel = Budget.DegradeLevel;
            RefreshDensities();
        }
        if (HasCamera) FxGround.Update(CameraPosition);
        double now = FxClock.Now;

        int roots = Roots.Count;
        for (int i = 0; i < roots; i++) Roots[i]?.Tick(now);
        Roots.Compact();

        if (now >= _nextCap)
        {
            _nextCap = now + DetailInterval;
            Capped.Select(CameraPosition, CrowdSettings.DetailedCharacters * PersistentPerCharacter, PersistentRange);
        }
        CrowdStats.LiveEffects = CountShown();
        FxRenderer.Flush(CameraPosition, GetViewport().World3D?.Scenario ?? default);

        WeaponTrail.TickAll(now);
        ItemShineDriver.TickAll(now);
        ItemShineLight.TickAll(now);
        FxLampLight.TickAll(now);
        TickWarming();
    }

    private static int CountShown()
    {
        int shown = 0;
        for (int i = 0; i < Roots.Count; i++)
            if (Roots[i] is { Shown: true }) shown++;
        return shown;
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
