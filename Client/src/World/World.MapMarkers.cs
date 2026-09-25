using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World
{
    private const float MarkerRingHalf = 0.5f;

    private abstract class MapMarker
    {
        public ObjInfo Obj = null!;
        public Label3D Tag = null!;
        public bool TagPlaced;

        public abstract float MinHeight { get; }

        public abstract float TagLift { get; }
    }

    private static Aabb MarkerVolume(MapMarker marker)
    {
        var origin = marker.Obj.Origin;
        var box = new Aabb(
            origin - new Vector3(TargetSymbol.MinRadius, 0f, TargetSymbol.MinRadius),
            new Vector3(TargetSymbol.MinRadius * 2f, marker.MinHeight, TargetSymbol.MinRadius * 2f));
        if (marker.Obj.Mi is { Mesh: not null } mi)
            box = box.Merge(XformAabb(mi.GlobalTransform, mi.Mesh.GetAabb()));
        return box;
    }

    private void MapInteractablesTick()
    {
        if (PlaceMarkerTags(_warpGates, _selectedGate)) UpdateWarpGateRing();
        if (PlaceMarkerTags(_anvils, _selectedAnvil)) UpdateAnvilRing();
    }

    private static bool PlaceMarkerTags<T>(List<T> markers, T? selected) where T : MapMarker
    {
        bool selectedMoved = false;
        foreach (var marker in markers)
        {
            if (marker.TagPlaced) continue;
            if (marker.Obj.Mi is { Mesh: not null }) marker.TagPlaced = true;
            var box = MarkerVolume(marker);
            var centre = box.GetCenter();
            marker.Tag.Position = new Vector3(centre.X, box.Position.Y + box.Size.Y + marker.TagLift, centre.Z);
            if (ReferenceEquals(marker, selected)) selectedMoved = true;
        }
        return selectedMoved;
    }

    private T? PickMarkerAt<T>(List<T> markers, Vector2 mouse, float pickRadius) where T : MapMarker
    {
        if (_camera == null || markers.Count == 0) return null;
        var from = _camera.ProjectRayOrigin(mouse);
        var dir = _camera.ProjectRayNormal(mouse);

        T? best = null;
        float bestDist = float.MaxValue;
        foreach (var marker in markers)
        {
            var anchor = marker.Tag.GlobalPosition;
            if (!RayAabbEntry(from, dir, MarkerVolume(marker), out float hitDist))
            {
                if (_camera.IsPositionBehind(anchor)) continue;
                if (_camera.UnprojectPosition(anchor).DistanceTo(mouse) > pickRadius) continue;
                hitDist = from.DistanceTo(anchor);
            }
            if (hitDist < bestDist) { bestDist = hitDist; best = marker; }
        }
        return best;
    }

    private static bool SelectMarker<T>(ref T? selected, T? marker) where T : MapMarker
    {
        if (ReferenceEquals(selected, marker)) return false;
        if (selected != null) selected.Tag.Modulate = UiTheme.GoldBright;
        selected = marker;
        if (marker != null) marker.Tag.Modulate = Colors.White;
        return true;
    }

    private void PlaceMarkerRing(ref MeshInstance3D? ring, MapMarker? selected)
    {
        if (selected == null)
        {
            if (ring != null) ring.Visible = false;
            return;
        }
        if (ring == null)
        {
            ring = new MeshInstance3D
            {
                Mesh = TargetSymbol.Mesh(),
                MaterialOverride = TargetSymbol.Material(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(ring);
        }
        var box = MarkerVolume(selected);
        TargetSymbol.Place(ring, selected.Obj.Origin, Mathf.Max(box.Size.X, box.Size.Z) * MarkerRingHalf);
    }

    private Node3D MarkerRoot(ref Node3D? root, string name)
    {
        if (root != null) return root;
        root = new Node3D { Name = name };
        AddChild(root);
        return root;
    }
}
