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
        RestorePartDefaults(e.Body, e.DefaultParts);
        GraftEquipment(e.Body, e.Race, e.Face, e.Gear, e.Hair, e.HelmetHidden);
        AttachWeapons(e.Body, e.Gear);
        e.WingAnims = AttachWings(e.Body, e.Gear, e.Race, _zone, scenes: SceneAt);
        e.WingsActive = true;
        System.Array.Clear(e.WingClips);
        AttachHandFx(e.Body, e.Gear, e.Race, _zone);
        RearmWornLook(e.Body, e.Gear);
        e.RenderDistance = -1f;
        RefreshEntityRenderCost(e);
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
}
