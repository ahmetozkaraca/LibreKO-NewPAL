using System.Collections.Generic;
using Godot;
using LibreKO.Network;

namespace LibreKO;

public partial class World
{
    private const float AnvilInteractRange = 10f;
    private const float AnvilPickRadius = 70f;
    private const float AnvilTagHeight = 4.5f;
    private const float AnvilMinHeight = 3f;
    private const float AnvilTagLift = 0.7f;

    private sealed class Anvil : MapMarker
    {
        public override float MinHeight => AnvilMinHeight;

        public override float TagLift => AnvilTagLift;
    }

    private readonly List<Anvil> _anvils = new();
    private Node3D? _anvilRoot;
    private Anvil? _selectedAnvil;
    private MeshInstance3D? _anvilRing;

    private void RebuildAnvils()
    {
        _anvils.Clear();
        _selectedAnvil = null;
        if (_anvilRing != null) _anvilRing.Visible = false;
        _anvilRoot?.QueueFree();
        _anvilRoot = null;

        foreach (var o in _objects)
        {
            if (o.EventType != Net.ObjectEventAnvil || o.EventId <= 0) continue;
            var tag = NamePlate.MapObject("Magic Anvil");
            tag.Modulate = UiTheme.GoldBright;
            tag.Position = o.Origin + new Vector3(0f, AnvilTagHeight, 0f);
            MarkerRoot(ref _anvilRoot, "Anvils").AddChild(tag);
            _anvils.Add(new Anvil { Obj = o, Tag = tag });
        }
    }

    private Anvil? PickAnvilAt(Vector2 mouse) => PickMarkerAt(_anvils, mouse, AnvilPickRadius);

    private bool TrySelectAnvil(Vector2 mouse)
    {
        if (!_worldReady) return false;
        var anvil = PickAnvilAt(mouse);
        if (anvil == null) return false;
        _selectedId = -1;
        _selfClip = null;
        StopAutoAttack();
        SelectWarpGate(null);
        SelectAnvil(anvil);
        return true;
    }

    private void SelectAnvil(Anvil? anvil)
    {
        if (SelectMarker(ref _selectedAnvil, anvil)) UpdateAnvilRing();
    }

    private void UpdateAnvilRing() => PlaceMarkerRing(ref _anvilRing, _selectedAnvil);

    private bool TryOpenAnvil(Vector2 mouse)
    {
        if (!_worldReady) return false;
        var anvil = PickAnvilAt(mouse);
        if (anvil == null) return false;
        SelectAnvil(anvil);
        OpenAnvil(anvil);
        return true;
    }

    private void OpenAnvil(Anvil anvil)
    {
        if (!_worldReady || _self == null || _selfDead) return;
        if (FlatDistance(_self.Position, anvil.Tag.GlobalPosition) > AnvilInteractRange)
        {
            CombatNotice("Move closer to the anvil.");
            return;
        }
        StopForInteraction();
        TryOperateObject((short)anvil.Obj.EventId, anvil.Obj.NpcId);
    }

    private bool HasNearbyAnvil()
    {
        if (!_worldReady || _self == null || _selfDead) return false;
        foreach (var anvil in _anvils)
            if (FlatDistance(_self.Position, anvil.Tag.GlobalPosition) <= AnvilInteractRange)
                return true;
        return false;
    }

    public bool OpenNearestAnvil()
    {
        if (!_worldReady || _self == null || _selfDead) return false;
        Anvil? best = null;
        float bestDist = AnvilInteractRange;
        foreach (var anvil in _anvils)
        {
            float d = FlatDistance(_self.Position, anvil.Tag.GlobalPosition);
            if (d <= bestDist) { bestDist = d; best = anvil; }
        }
        if (best == null) return false;
        SelectAnvil(best);
        OpenAnvil(best);
        return true;
    }

    private Node3D? AnvilAnchor(int eventId)
    {
        foreach (var anvil in _anvils)
        {
            if (anvil.Obj.EventId != eventId) continue;
            return anvil.Obj.Mi ?? (Node3D)anvil.Tag;
        }
        return _selectedAnvil?.Obj.Mi ?? (Node3D?)_selectedAnvil?.Tag;
    }
}
