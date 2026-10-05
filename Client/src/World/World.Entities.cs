using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World
{
    private readonly Dictionary<int, string[]> _pendingRedress = new();
    private readonly List<int> _redressReady = new();

    private void OnLookChange(int id, int lookSlot, int itemId, short durability)
    {
        if (id == _myId) return;
        if (!_ents.TryGetValue(id, out var e) || e.IsNpc) return;
        int gearIndex = GearIndexForLookSlot(lookSlot);
        if (gearIndex < 0) return;

        if (e.Gear.Length < InventoryConstants.VisualSlotCount)
            System.Array.Resize(ref e.Gear, InventoryConstants.VisualSlotCount);
        e.Gear[gearIndex] = itemId;

        QueueRedress(id, e);
    }

    private void QueueRedress(int id, Ent e)
    {
        _lookPaths.Clear();
        CollectLookPaths(_lookPaths, e.IsNpc, e.Race, e.Face, e.Hair, e.Gear, e.HelmetHidden,
                         e.NpcType, e.NpcId, clanGrade: 0);
        var paths = _lookPaths.ToArray();
        if (ScenesReady(paths))
        {
            _pendingRedress.Remove(id);
            RedressEntity(e);
        }
        else _pendingRedress[id] = paths;
    }

    private void ProcessPendingRedress()
    {
        if (_pendingRedress.Count == 0) return;
        _redressReady.Clear();
        foreach (var (id, paths) in _pendingRedress)
            if (!_ents.ContainsKey(id) || ScenesReady(paths)) _redressReady.Add(id);
        foreach (int id in _redressReady)
        {
            _pendingRedress.Remove(id);
            if (_ents.TryGetValue(id, out var e)) RedressEntity(e);
        }
    }

    private void RedressEntity(Ent e)
    {
        e.RigPaths = null;
        if (e.CrowdSlot >= 0)
        {
            ApplyCrowdLook(e);
            if (e.Rig == null) e.HitFxBox = ScaledBounds(e.CrowdModel!, e.Scale);
        }
        if (e.Anim == null || e.DefaultParts.Count == 0)
            return;
        CharacterMerge.Remove(e.Body);
        RestorePartDefaults(e.Body, e.DefaultParts);
        GraftEquipment(e.Body, e.Race, e.Face, e.Gear, e.Hair, e.HelmetHidden);
        AttachWeapons(e.Body, e.Gear);
        e.WingAnims = AttachWings(e.Body, e.Gear, e.Race, _zone, scenes: SceneAt);
        e.WingsActive = true;
        System.Array.Clear(e.WingClips);
        if (e.Sitting)
        {
            e.Hover = ResolveHoverClips(e.Body, e.Anim);
            e.Clip = null;
        }
        AttachHandFx(e.Body, e.Gear, e.Race, _zone);
        RearmWornLook(e.Body, e.Gear);
        e.RenderDistance = -1f;
        RefreshEntityRenderCost(e);
        MergeRigParts(e);
        e.HitFxBox = null;
        e.TierStale = true;
    }

    private static int GearIndexForLookSlot(int lookSlot)
        => System.Array.IndexOf(InventoryConstants.VisualSlots, lookSlot);

    private void OnEntityHp(int id, int hp, int maxHp, int damage)
    {
        if (!_ents.TryGetValue(id, out var e)) return;
        int old = e.MaxHp > 0 ? e.Hp : hp;
        e.Hp = hp; e.MaxHp = maxHp;
        if (e.IsNpc || e.Attackable) { _lastHitId = id; _lastHitAt = Now(); }
        int shown = damage != 0 ? Mathf.Abs(damage) : Mathf.Max(0, old - hp);
        if (shown > 0)
        {
            CombatLogAdd($"You hit {e.Name} for {shown:n0} damage.", CombatLogKind.Damage);
            Floaters?.Damage(id, shown);
            if (hp > 0 && !e.Dead)
            {
                AudioStruck(id);
            }
        }
        else if (hp - old > 0 && old > 0)
        {
            CombatLogAdd($"{e.Name} recovered {hp - old:n0} HP.", CombatLogKind.Recovery);
            Floaters?.Cure(id, hp - old);
        }
    }

    public const float BridgeLoweredPitch = 110.0f;
    private const int BridgeRaised = 0;
    private const int BridgeLowered = 2;
    private const string BridgeFloorName = "BridgeFloor";

    private void ApplyPlainNpcBridgeState(Ent e, int gateOpen)
    {
        e.GateOpen = gateOpen;
        if (e.BridgeVisual == null || !GodotObject.IsInstanceValid(e.BridgeVisual))
            e.BridgeVisual = e.Body.GetNodeOrNull<Node3D>(ModelNodeName) ?? e.Body.FindChild(ModelNodeName, true, false) as Node3D;

        if (gateOpen == BridgeLowered)
        {
            if (e.BridgeVisual != null)
                e.BridgeVisual.RotationDegrees = new Vector3(BridgeLoweredPitch, 0, 0);

            if (e.BridgeFloor == null || !GodotObject.IsInstanceValid(e.BridgeFloor))
            {
                e.Body.ForceUpdateTransform();
                var faces = new List<Vector3>();
                CollectFaces(e.Body, faces);
                if (faces.Count > 0)
                {
                    var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
                    shape.SetFaces(faces.ToArray());
                    var floor = new StaticBody3D { Name = BridgeFloorName, CollisionLayer = WorldCollisionLayer, CollisionMask = 0 };
                    floor.AddChild(new CollisionShape3D { Shape = shape });
                    _entities.AddChild(floor);
                    e.BridgeFloor = floor;
                }
            }
            else e.BridgeFloor.CollisionLayer = WorldCollisionLayer;
        }
        else if (gateOpen == BridgeRaised)
        {
            if (e.BridgeVisual != null)
                e.BridgeVisual.RotationDegrees = Vector3.Zero;

            if (e.BridgeFloor != null && GodotObject.IsInstanceValid(e.BridgeFloor))
                e.BridgeFloor.CollisionLayer = 0;
        }
    }

    private static void CollectFaces(Node node, List<Vector3> faces)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } mi)
        {
            var xform = mi.GlobalTransform;
            foreach (var v in mesh.GetFaces()) faces.Add(xform * v);
        }
        foreach (var child in node.Kids()) CollectFaces(child, faces);
    }
}
