using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World
{
    private const int RigsPerModel = 12;
    private const int RigWarmPerModel = 2;
    private const string RigShelfName = "RigShelf";

    private sealed class PooledRig
    {
        public required string Path;
        public required Node3D Visual;
        public required AnimationPlayer? Anim;
        public required Skeleton3D? Skeleton;
        public required Flinch? Flinch;
        public required Dictionary<int, MeshInstance3D> Parts;
        public required Dictionary<int, (Mesh? Mesh, Skin? Skin)> Defaults;
        public required Dictionary<int, bool> Shown;
        public required List<GeometryInstance3D> Geometry;
        public required HashSet<Node> SkeletonKids;
        public double ShelvedAt;
    }

    private readonly Dictionary<string, Queue<PooledRig>> _rigShelves = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _rigWarmFlinch = new(StringComparer.Ordinal);
    private readonly Queue<string> _rigWarm = new();
    private readonly List<Node> _rigStrip = new();
    private Node3D? _rigShelf;

    private PooledRig TakeRig(string path, PackedScene scene, float scale, bool flinch, double now)
    {
        var rig = _rigShelves.TryGetValue(path, out var shelf) && shelf.Count > 0 && RigPool.Reusable(shelf.Peek().ShelvedAt, now, CastFxMaxLife)
            ? shelf.Dequeue()
            : BuildRig(path, scene, flinch);
        rig.Visual.GetParent()?.RemoveChild(rig.Visual);
        rig.Visual.Transform = Transform3D.Identity;
        rig.Visual.Scale = new Vector3(scale, scale, scale);
        if (rig.Anim != null) rig.Anim.Active = true;
        FxFollow.Forget();
        return rig;
    }

    private PooledRig BuildRig(string path, PackedScene scene, bool flinch)
    {
        var (visual, anim) = MakeRig(scene, 1f);
        var skeleton = visual.FindFirst<Skeleton3D>();
        var layer = flinch ? Flinch.Attach(visual) : null;
        var parts = BodyParts(visual);
        var defaults = new Dictionary<int, (Mesh? Mesh, Skin? Skin)>();
        var shown = new Dictionary<int, bool>();
        foreach (var (index, mi) in parts)
        {
            defaults[index] = (mi.Mesh, mi.Skin);
            shown[index] = mi.Visible;
        }
        var kids = new HashSet<Node>(ReferenceEqualityComparer.Instance);
        if (skeleton != null)
            foreach (var child in skeleton.Kids()) kids.Add(child);
        return new PooledRig
        {
            Path = path, Visual = visual, Anim = anim, Skeleton = skeleton, Flinch = layer,
            Parts = parts, Defaults = defaults, Shown = shown,
            Geometry = visual.FindAll<GeometryInstance3D>(), SkeletonKids = kids,
        };
    }

    private void ReleaseRig(Ent e)
    {
        var rig = e.Pooled!;
        e.Pooled = null;
        ResetRig(rig);
        if (!_rigShelves.TryGetValue(rig.Path, out var shelf)) _rigShelves[rig.Path] = shelf = new Queue<PooledRig>();
        if (shelf.Count >= RigsPerModel)
        {
            ForgetAnimations(rig.Anim);
            rig.Visual.QueueFree();
            return;
        }
        rig.Visual.GetParent()?.RemoveChild(rig.Visual);
        rig.Visual.Transform = EntityXform(e) * rig.Visual.Transform;
        rig.ShelvedAt = Now();
        RigShelf().AddChild(rig.Visual);
        shelf.Enqueue(rig);
        FxFollow.Forget();
    }

    private void ResetRig(PooledRig rig)
    {
        FxSystem.ReleasePinnedTo(rig.Visual);
        if (rig.Skeleton != null)
        {
            FxSystem.ReleasePinnedTo(rig.Skeleton);
            FxFollow.DropAnchors(rig.Skeleton);
            _rigStrip.Clear();
            foreach (var child in rig.Skeleton.Kids())
                if (!rig.SkeletonKids.Contains(child)) _rigStrip.Add(child);
            foreach (var child in _rigStrip)
            {
                rig.Skeleton.RemoveChild(child);
                child.QueueFree();
            }
            _rigStrip.Clear();
        }
        foreach (var (index, mi) in rig.Parts)
        {
            var (mesh, skin) = rig.Defaults[index];
            ItemShine.Clear(mi);
            mi.Mesh = mesh;
            mi.Skin = skin;
            mi.MaterialOverlay = null;
            mi.MaterialOverride = null;
            mi.Visible = rig.Shown[index];
        }
        foreach (var geometry in rig.Geometry) geometry.Transparency = 0f;
        rig.Visual.Visible = true;
        rig.Visual.ProcessMode = ProcessModeEnum.Inherit;
        rig.Flinch?.Stop();
        if (rig.Anim == null) return;
        rig.Anim.Stop();
        rig.Anim.ClearQueue();
        rig.Anim.SpeedScale = 1f;
        rig.Anim.Active = false;
        if (TrackOf(rig.Anim) is { } track)
        {
            track.Playing = "";
            track.Loop = "";
        }
    }

    private Node3D RigShelf()
    {
        if (_rigShelf != null && GodotObject.IsInstanceValid(_rigShelf)) return _rigShelf;
        _rigShelf = new Node3D { Name = RigShelfName, Visible = false, ProcessMode = ProcessModeEnum.Disabled };
        _entities.AddChild(_rigShelf);
        return _rigShelf;
    }

    private void QueueRigWarm(string path, bool flinch)
    {
        if (_rigWarmFlinch.ContainsKey(path)) return;
        _rigWarmFlinch[path] = flinch;
        for (int i = 0; i < RigWarmPerModel; i++) _rigWarm.Enqueue(path);
    }

    private bool WarmOneRig()
    {
        while (_rigWarm.Count > 0)
        {
            string path = _rigWarm.Dequeue();
            if (SceneNow(path) is not { } scene) continue;
            if (!_rigShelves.TryGetValue(path, out var shelf)) _rigShelves[path] = shelf = new Queue<PooledRig>();
            if (shelf.Count >= RigWarmPerModel) continue;
            var rig = BuildRig(path, scene, _rigWarmFlinch[path]);
            ResetRig(rig);
            rig.ShelvedAt = double.NegativeInfinity;
            RigShelf().AddChild(rig.Visual);
            shelf.Enqueue(rig);
            return true;
        }
        return false;
    }

    private void ClearRigPool()
    {
        foreach (var shelf in _rigShelves.Values)
            foreach (var rig in shelf) ForgetAnimations(rig.Anim);
        _rigShelves.Clear();
        _rigWarm.Clear();
        _rigWarmFlinch.Clear();
        _rigShelf = null;
    }
}
