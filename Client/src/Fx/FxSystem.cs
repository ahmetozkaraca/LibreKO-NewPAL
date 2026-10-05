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
    private const int CharacterPruneAbove = 4096;

    private static FxSystem? _instance;
    private static Viewport? _mainViewport;
    private static float _targetFrameSeconds = 1f / (float)ResolutionGovernor.FallbackTargetFps;
    private static readonly List<(Node Node, int Frames)> Warming = new();
    private static readonly HashSet<Node> CharacterBodies = new(ReferenceEqualityComparer.Instance);
    private static readonly List<FxInstance> Unpinned = new();
    private static int _degradeLevel;
    private static double _nextCap;

    private Node? _scene;

    internal static readonly FxBudget Budget = new();
    internal static readonly FxTickList<FxInstance> Roots = new();
    internal static readonly FxCapList Capped = new();
    internal static readonly FxAnchorIndex<Node3D, FxInstance> Pins = new();

    internal static Node3D? LocalBody { get; set; }
    internal static Vector3 CameraPosition { get; private set; }
    internal static bool HasCamera { get; private set; }
    internal static Rid? Scenario { get; private set; }
    internal static int ShownEffects { get; private set; }

    public static void Ensure()
    {
        if (_instance != null && IsInstanceValid(_instance)) return;
        if (Engine.GetMainLoop() is not SceneTree tree) return;
        FxClock.Register();
        _mainViewport = tree.Root;
        Scenario = tree.Root.FindWorld3D()?.Scenario;
        _instance = new FxSystem { Name = nameof(FxSystem), ProcessPriority = TickOrder };
        tree.Root.CallDeferred(Node.MethodName.AddChild, _instance);
    }

    internal static bool InMainView(Node node) => _mainViewport == null || node.GetViewport() == _mainViewport;

    internal static bool NearPoint(Vector3 at, bool wasNear)
    {
        if (!HasCamera) return true;
        float limit = wasNear ? FarDistance : NearDistance;
        return at.DistanceSquaredTo(CameraPosition) <= limit * limit;
    }

    internal static bool IsCharacterBody(Node node) => CharacterBodies.Contains(node);

    internal static float DensityFor(FxAudience audience, bool budgeted) =>
        CrowdSettings.ParticleDensity * (budgeted ? Budget.Density(audience) : 1f);

    internal static void ShownChanged(bool shown)
    {
        int step = shown ? 1 : -1;
        ShownEffects += step;
        FxLayer.Users += step;
    }

    public static void SetCharacterDetail(Node body, bool near)
    {
        if (CharacterBodies.Count > CharacterPruneAbove) CharacterBodies.RemoveWhere(n => !IsInstanceValid(n));
        CharacterBodies.Add(body);
        Detail(body, near);
    }

    private static void Detail(Node node, bool near)
    {
        switch (node)
        {
            case FxInstance fx:
                if (fx.DetailOnly) fx.SetDetail(near);
                return;
            case WeaponTrail trail:
                trail.SetDetail(near);
                break;
            case ItemShineLight light:
                light.SetDetail(near);
                break;
            case FxWeaponGlow glow:
                glow.SetDetail(near);
                break;
            case ItemShineDriver shine:
                shine.SetDetail(near);
                break;
        }
        foreach (var child in node.Kids()) Detail(child, near);
    }

    internal static void ReleasePinnedTo(Node3D anchor)
    {
        Unpinned.Clear();
        Pins.Take(anchor, Unpinned);
        foreach (var fx in Unpinned) Fx.Release(fx);
        Unpinned.Clear();
    }

    internal static void Warm(FxInstance root) => Warming.Add((root, WarmFrames));

    internal static void Warm(Node3D holder) => Warming.Add((holder, WarmFrames + 1));

    internal static void Stop()
    {
        foreach (var (node, _) in Warming)
            if (IsInstanceValid(node)) node.QueueFree();
        Warming.Clear();
        ReleaseDetached();
        Roots.Clear();
        Capped.Clear();
        Pins.Clear();
        FxFollow.Forget();
    }

    public override void _EnterTree()
    {
        _mainViewport = GetViewport();
        Scenario = _mainViewport.FindWorld3D()?.Scenario;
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
        _targetFrameSeconds = (float)(ResolutionGovernor.FrameMs(Config.TargetFps,
            DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen()), Config.VSync) / TimeUnits.MsPerSecond);

    private static void RefreshDensities()
    {
        for (int i = 0; i < Roots.Count; i++) Roots[i]?.RefreshDensity();
    }

    private static void ReleaseDetached()
    {
        for (int i = 0; i < Roots.Count; i++)
            if (Roots[i] is { Detached: true } root) Fx.Release(root);
        Roots.Compact();
    }

    private static void Rebase()
    {
        for (int i = 0; i < Roots.Count; i++) Roots[i]?.Rebase();
    }

    public override void _Process(double delta)
    {
        if (Fx.ShuttingDown) return;
        using var scope = Perf.Measure(Perf.Section.FxFrame);
        if (FxClock.Advance(delta)) Rebase();
        FxFollow.BeginFrame();
        var camera = GetViewport().GetCamera3D();
        HasCamera = camera != null;
        if (camera != null) CameraPosition = camera.GlobalPosition;
        var scene = GetTree().CurrentScene;
        if (scene != _scene)
        {
            _scene = scene;
            Scenario = GetViewport().FindWorld3D()?.Scenario;
            ReleaseDetached();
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
            WeaponTrail.Select(CameraPosition);
            ItemShineDriver.Select(CameraPosition);
            ItemShineLight.Select(CameraPosition);
            FxLampLight.Rank(CameraPosition);
        }
        CrowdStats.LiveEffects = ShownEffects;
        FxRenderer.Flush(now);

        WeaponTrail.TickAll();
        ItemShineLight.TickAll(now);
        FxLampLight.TickAll(now);
        TickWarming();
        FxFollow.EndFrame();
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
