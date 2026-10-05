using System.Collections.Generic;
using Godot;

namespace LibreKO;

public static class Fx
{
    private const int PoolLimit = 512;
    private const float WarmDistance = 3f;
    private const float WarmScale = 0.001f;
    private const string WarmHolderName = "FxWarm";
    private const string BakedKind = "baked";

    private static readonly Stack<FxInstance> Pool = new();
    internal static bool ShuttingDown { get; private set; }

    public static void BeginShutdown(Node? root)
    {
        ShuttingDown = true;
        FxRegistry.Clear();
        FxSystem.Stop();
        while (Pool.TryPop(out var pooled))
            if (GodotObject.IsInstanceValid(pooled)) pooled.Free();
        if (root != null) StopFxUnder(root);
        FxRenderer.Clear();
    }

    public static float AuthoredVelocity(string name) => FxLibrary.Definition(name)?.Velocity ?? 0f;

    public static float AuthoredCentreY(string name) => FxLibrary.Definition(name)?.CentreY ?? 0f;

    public static bool LoopsForever(string name) => FxLibrary.Definition(name)?.LoopsForever ?? false;

    public static bool Has(string name) => FxLibrary.Definition(name) != null;

    public static string? NameForId(int fxId) => FxLibrary.NameForId(fxId);

    public static Node3D? Spawn(string name, Node parent, Vector3 pos, bool oneShot = false,
        float sizeScale = 1f, bool forceAdditive = false) =>
        Place(name, parent, pos, oneShot, sizeScale, forceAdditive, FxGrade.Full, budgeted: false);

    internal static FxInstance? Place(string name, Node parent, Vector3 pos, bool oneShot, float sizeScale,
        bool forceAdditive, FxGrade grade, bool budgeted, FxAudience audience = FxAudience.Self)
    {
        if (Prepare(name, grade) is not { } def) return null;
        var root = Take();
        root.Launch(def, pos, oneShot ? def.OneShotLife(grade) : def.Life, oneShot, budgeted, grade, sizeScale,
            forceAdditive, audience);
        root.PlaceInTree();
        parent.AddChild(root);
        return FxRegistry.Track(root, name, BakedKind, def.Bounds(sizeScale));
    }

    internal static FxInstance? Emit(string name, Transform3D world, bool oneShot, FxGrade grade, FxAudience audience,
        float sizeScale = 1f)
    {
        if (Prepare(name, grade) is not { } def || FxSystem.Scenario is not { IsValid: true } scenario) return null;
        var root = Take();
        root.Launch(def, world.Origin, oneShot ? def.OneShotLife(grade) : def.Life, poolable: true, budgeted: true,
            grade, sizeScale, forceAdditive: false, audience);
        root.PlaceDetached(scenario, world);
        return root;
    }

    public static void SetShown(Node node, bool shown)
    {
        if (node is Node3D visual) visual.Visible = shown;
    }

    public static void Free(Node? node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node)) return;
        if (node is Node3D fx) Recycle(fx);
        else node.QueueFree();
    }

    public static void Recycle(Node3D node)
    {
        if (node is not FxInstance root)
        {
            node.QueueFree();
            return;
        }
        root.Poolable = true;
        Release(root);
    }

    internal static void Release(FxInstance root)
    {
        if (root.Parked || root.IsQueuedForDeletion()) return;
        if (root.Detached)
        {
            root.Deactivate();
            Park(root);
            return;
        }
        FxRegistry.Untrack(root);
        if (!root.Poolable || ShuttingDown)
        {
            root.QueueFree();
            return;
        }
        root.GetParent()?.RemoveChild(root);
        Park(root);
    }

    public static void Warm(IEnumerable<string> names, Node3D camera)
    {
        if (ShuttingDown) return;
        FxSystem.Ensure();
        var holder = new Node3D
        {
            Name = WarmHolderName,
            Position = new Vector3(0f, 0f, -WarmDistance),
            Scale = Vector3.One * WarmScale,
        };
        camera.AddChild(holder);
        foreach (var name in names)
            if (Place(name, holder, Vector3.Zero, oneShot: false, 1f, false, FxGrade.Full, budgeted: false) is { } root)
            {
                root.Poolable = true;
                FxSystem.Warm(root);
            }
        FxSystem.Warm(holder);
    }

    private static FxDefinition? Prepare(string name, FxGrade grade)
    {
        if (ShuttingDown || Perf.SkipFx || grade == FxGrade.Skip) return null;
        var def = FxLibrary.Definition(name);
        if (def == null)
        {
            GD.PushWarning($"[fx] no baked descriptor for '{name}'");
            return null;
        }
        FxSystem.Ensure();
        return def;
    }

    private static void Park(FxInstance root)
    {
        root.Parked = true;
        if (Pool.Count < PoolLimit && !ShuttingDown) Pool.Push(root);
        else if (root.IsInsideTree()) root.QueueFree();
        else root.Free();
    }

    private static FxInstance Take()
    {
        while (Pool.TryPop(out var pooled))
            if (GodotObject.IsInstanceValid(pooled) && !pooled.IsQueuedForDeletion()) return pooled;
        return new FxInstance();
    }

    private static void StopFxUnder(Node node)
    {
        if (node is FxInstance or FxWeaponGlow && GodotObject.IsInstanceValid(node))
        {
            node.QueueFree();
            return;
        }
        foreach (var child in node.Kids())
            StopFxUnder(child);
    }
}
