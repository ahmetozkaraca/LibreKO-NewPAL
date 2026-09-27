using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;

namespace LibreKO;

public partial class SceneryBuilder : Node3D
{
    private const float LargeFootprint = 15f;
    private const float SmallCullDist = 200f;
    private const float DetailCullDist = 60f;
    private const float LargeCullDist = 700f;
    private const float DitherBand = 30f;
    private const float InstanceCell = 128f;
    private const int MaxOccluderTriangles = 4096;
    private const int InstanceMin = 2;
    private const int InstanceBatch = 24;
    private const double FrameBudgetMs = 8.0;
    private const float CellHalfDiagonal = 0.7072f;
    private const string ObjectDir = "res://assets/objects/";
    private const string ObjectExt = ".glb";
    private const string KoMarker = "__ko_f";
    private const string SourceMarker = "_s";
    private const string DestMarker = "_d";
    private const string AnimMarker = "_a";
    private const uint FlagAlphaBlend = 0x001;
    private const uint FlagTwoSided = 0x004;
    private const uint FlagBillboard = 0x008;
    private const uint FlagNearest = 0x010;
    private const uint FlagNoLight = 0x040;
    private const uint FlagNoZWrite = 0x100;
    private const uint FlagNoZTest = 0x400;
    private const int BlendOne = 2;

    private const float InstanceCullPad = InstanceCell * CellHalfDiagonal;

    public enum SceneryClass
    {
        Auto,
        Structure,
        Prop,
        Detail,
    }

    public sealed class Item
    {
        public string Key = "";
        public Transform3D Xform;
        public SceneryClass Class;
        public bool Standalone;
        public MeshInstance3D? Node;
        public Mesh? Mesh;
    }

    private sealed class KeyInfo
    {
        public required PackedScene Scene;
        public required bool NeedsScene;
        public required Mesh[] Meshes;
        public required Aabb Bounds;
        public Mesh? Mesh => NeedsScene ? null : Meshes[0];
        public bool Dithered;
        public bool OccluderTried;
        public ArrayOccluder3D? Occluder;
    }

    private readonly record struct Culled(GeometryInstance3D Node, float BaseDistance, float Pad);

    private sealed class Animated(AnimationPlayer player, Vector3 origin, float baseDistance, float pad)
    {
        public readonly AnimationPlayer Player = player;
        public readonly Vector3 Origin = origin;
        public readonly float BaseDistance = baseDistance;
        public readonly float Pad = pad;
        public bool Active = player.Active;
    }

    private readonly Dictionary<(KeyInfo Info, int Cx, int Cz, bool Large, SceneryClass Class), List<Item>> _buckets = new();
    private readonly List<(KeyInfo Info, Transform3D Xform)> _occluding = new();
    private readonly List<Culled> _culled = new();
    private readonly List<Animated> _animated = new();
    private readonly List<BaseMaterial3D> _dithered = new();
    private readonly HashSet<Material> _owned = new();
    private int _placed;
    private int _missing;

    public bool DistanceCulling = true;
    public float ViewDistance = Config.ViewDistance;
    public float Detail = Config.ObjectDetail;

    private float Reach => ViewDistance * Detail;

    public static Transform3D PlacementTransform(Terrain terrain, Vector3 koPos, Quaternion koRot, Vector3 scale)
    {
        var q = new Quaternion(koRot.X, -koRot.Y, -koRot.Z, koRot.W).Normalized();
        return new Transform3D(terrain.Transform.Basis * new Basis(q) * Basis.FromScale(scale),
            terrain.KoToWorld(koPos.X, koPos.Y, koPos.Z));
    }

    public Task BuildAsync(IReadOnlyList<Item> items) => Run(items, paced: true);

    public void Build(IReadOnlyList<Item> items) => Run(items, paced: false).GetAwaiter().GetResult();

    private bool Alive => IsInstanceValid(this) && IsInsideTree();

    private GeometryInstance3D.ShadowCastingSetting SmallShadow => DistanceCulling
        ? GeometryInstance3D.ShadowCastingSetting.Off
        : GeometryInstance3D.ShadowCastingSetting.On;

    private async Task Run(IReadOnlyList<Item> items, bool paced)
    {
        var tree = paced ? GetTree() : null;
        var byKey = new Dictionary<string, List<Item>>();
        foreach (var item in items)
        {
            if (!byKey.TryGetValue(item.Key, out var list)) byKey[item.Key] = list = new List<Item>();
            list.Add(item);
        }

        var pending = new PendingLoads();
        foreach (var (key, list) in byKey)
        {
            string path = PathOf(key);
            if (ResourceLoader.Exists(path) && ResourceLoader.LoadThreadedRequest(path) == Error.Ok)
                pending.Add(key);
            else
                Place(key, OriginalModels.Load(key), list);
        }

        var watch = Stopwatch.StartNew();
        while (pending.Count > 0)
        {
            bool took = pending.TakeFinished(
                key => !paced || Loaded(key),
                key => Place(key, ResourceLoader.LoadThreadedGet(PathOf(key)) as PackedScene, byKey[key]),
                () => paced && watch.Elapsed.TotalMilliseconds >= FrameBudgetMs);
            if (tree == null || pending.Count == 0 || (took && watch.Elapsed.TotalMilliseconds < FrameBudgetMs))
                continue;
            await NextFrame(tree);
            if (!Alive)
            {
                await Abandon(tree, pending);
                return;
            }
            watch.Restart();
        }

        var instances = new Node3D { Name = "Instances" };
        AddChild(instances);
        int made = 0, batched = 0;
        foreach (var (cell, bucket) in _buckets)
        {
            if (bucket.Count < InstanceMin)
            {
                foreach (var item in bucket) AddNode(item, cell.Info, cell.Large);
            }
            else
            {
                instances.AddChild(MakeMultiMesh(bucket, cell.Info, cell.Large, cell.Class));
                made++;
            }
            if (tree == null || ++batched % InstanceBatch != 0) continue;
            await NextFrame(tree);
            if (!Alive) return;
        }
        _buckets.Clear();

        AddOccluders();
        GD.Print($"[objects] {_placed} placements, {made} multimeshes, {_occluding.Count} occluders, "
                 + $"{_dithered.Count} dithered materials, {_missing} unbaked");
    }

    private static string PathOf(string key) => KitModels.IsKit(key) ? KitModels.PathOf(key) : ObjectDir + key + ObjectExt;

    private static bool Loaded(string key) =>
        ResourceLoader.LoadThreadedGetStatus(PathOf(key)) != ResourceLoader.ThreadLoadStatus.InProgress;

    private static SignalAwaiter NextFrame(SceneTree tree) => tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

    private static async Task Abandon(SceneTree tree, PendingLoads pending)
    {
        while (true)
        {
            pending.TakeFinished(Loaded, key => ResourceLoader.LoadThreadedGet(PathOf(key)), () => false);
            if (pending.Count == 0) return;
            await NextFrame(tree);
        }
    }

    private void Place(string key, PackedScene? scene, List<Item> items)
    {
        Diag.Step("object", key);
        var info = scene == null ? null : Resolve(scene, KitModels.IsKit(key));
        if (info == null)
        {
            _missing++;
            GD.Print($"[objects] no model for '{key}' — not in object.src, drawing nothing");
            return;
        }
        var large = new bool[items.Count];
        bool anyLarge = false;
        for (int i = 0; i < items.Count; i++)
            anyLarge |= large[i] = IsLarge(info.Bounds, items[i]);
        if (DistanceCulling && !anyLarge) Dither(info);
        for (int i = 0; i < items.Count; i++)
            PlaceItem(info, items[i], large[i]);
    }

    private KeyInfo? Resolve(PackedScene scene, bool kit)
    {
        var probe = scene.Instantiate<Node3D>();
        try
        {
            if (probe.FindFirst<AnimationPlayer>() != null || RequiresCompleteScene(probe))
            {
                ConfigureMaterials(probe);
                var meshes = new List<Mesh>();
                foreach (var mi in probe.FindAll<MeshInstance3D>())
                    if (mi.Mesh != null && !meshes.Contains(mi.Mesh)) meshes.Add(mi.Mesh);
                if (kit)
                    foreach (var m in meshes) KitModels.UseVertexColors(m);
                return new KeyInfo
                {
                    Scene = scene, NeedsScene = true, Meshes = meshes.ToArray(), Bounds = SceneBounds(probe),
                };
            }
            if (FindFirstMesh(probe) is not { } mesh) return null;
            ConfigureMaterials(mesh);
            if (kit) KitModels.UseVertexColors(mesh);
            return new KeyInfo
            {
                Scene = scene, NeedsScene = false, Meshes = new[] { mesh }, Bounds = mesh.GetAabb(),
            };
        }
        finally
        {
            probe.Free();
        }
    }

    private static float SmallReach(KeyInfo info) => info.Dithered ? DitherBand + RenderRange.Hysteresis : 0f;

    private static bool IsLarge(Aabb bounds, Item item)
    {
        if (item.Class != SceneryClass.Auto) return item.Class == SceneryClass.Structure;
        var scale = item.Xform.Basis.Scale.Abs();
        return MathF.Max(bounds.Size.X * scale.X, bounds.Size.Z * scale.Z) >= LargeFootprint;
    }

    private static float LargeDistance(KeyInfo info) =>
        info.Occluder != null ? RenderRange.TerrainFull : LargeCullDist;

    private void PlaceItem(KeyInfo info, Item item, bool large)
    {
        _placed++;
        if (info.NeedsScene)
        {
            PlaceScene(info, item, large);
            return;
        }

        item.Mesh = info.Mesh;
        if (large && item.Class == SceneryClass.Auto && DistanceCulling && OccluderFor(info) != null)
            _occluding.Add((info, item.Xform));
        if (item.Standalone)
        {
            AddNode(item, info, large);
            return;
        }
        var cell = (info, Mathf.FloorToInt(item.Xform.Origin.X / InstanceCell),
                    Mathf.FloorToInt(item.Xform.Origin.Z / InstanceCell), large, item.Class);
        if (!_buckets.TryGetValue(cell, out var bucket)) _buckets[cell] = bucket = new List<Item>();
        bucket.Add(item);
    }

    private void PlaceScene(KeyInfo info, Item item, bool large)
    {
        var instance = info.Scene.Instantiate<Node3D>();
        ItemShineLight.MarkScenery(instance);
        instance.Transform = item.Xform;
        float baseDistance = large ? LargeCullDist : SmallCullDist;
        float reach = large ? 0f : SmallReach(info);
        foreach (var mi in instance.FindAll<MeshInstance3D>())
        {
            Cull(mi, baseDistance, reach);
            if (!large) mi.CastShadow = SmallShadow;
        }
        if (instance.FindFirst<AnimationPlayer>() is { } animation)
        {
            var names = animation.GetAnimationList();
            if (names.Length > 0) animation.Play(names[0]);
            if (DistanceCulling) _animated.Add(new Animated(animation, item.Xform.Origin, baseDistance, reach));
        }
        AddChild(instance);
        item.Node = instance.FindFirst<MeshInstance3D>();
    }

    private void AddNode(Item item, KeyInfo info, bool large)
    {
        var mi = new MeshInstance3D
        {
            Mesh = info.Mesh,
            Transform = item.Xform,
            Layers = 1u | ItemShineLight.SceneryLayer,
        };
        if (large) Cull(mi, LargeDistance(info), 0f);
        else
        {
            mi.CastShadow = SmallShadowFor(item.Class);
            Cull(mi, SmallDistance(item.Class), SmallReach(info));
        }
        item.Node = mi;
        AddChild(mi);
    }

    private MultiMeshInstance3D MakeMultiMesh(List<Item> bucket, KeyInfo info, bool large, SceneryClass cls)
    {
        var centre = Vector3.Zero;
        foreach (var item in bucket) centre += item.Xform.Origin;
        centre /= bucket.Count;

        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = info.Mesh,
            InstanceCount = bucket.Count,
        };
        for (int i = 0; i < bucket.Count; i++)
        {
            var x = bucket[i].Xform;
            mm.SetInstanceTransform(i, new Transform3D(x.Basis, x.Origin - centre));
        }
        var mmi = new MultiMeshInstance3D
        {
            Multimesh = mm,
            Layers = 1u | ItemShineLight.SceneryLayer,
            Position = centre,
            CastShadow = large ? GeometryInstance3D.ShadowCastingSetting.On : SmallShadowFor(cls),
        };
        if (large) Cull(mmi, LargeDistance(info), InstanceCullPad);
        else Cull(mmi, SmallDistance(cls), InstanceCullPad + SmallReach(info));
        return mmi;
    }

    private GeometryInstance3D.ShadowCastingSetting SmallShadowFor(SceneryClass cls) => cls switch
    {
        SceneryClass.Prop => GeometryInstance3D.ShadowCastingSetting.On,
        SceneryClass.Detail => GeometryInstance3D.ShadowCastingSetting.Off,
        _ => SmallShadow,
    };

    private static float SmallDistance(SceneryClass cls) => cls == SceneryClass.Detail ? DetailCullDist : SmallCullDist;

    private void Cull(GeometryInstance3D node, float baseDistance, float pad)
    {
        if (!DistanceCulling) return;
        node.VisibilityRangeEnd = baseDistance * Reach + pad;
        node.VisibilityRangeEndMargin = RenderRange.Hysteresis;
        node.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
        _culled.Add(new Culled(node, baseDistance, pad));
    }

    public void ApplyViewDistance(float viewDistance, float detail)
    {
        ViewDistance = viewDistance;
        Detail = detail;
        foreach (var c in _culled)
            if (IsInstanceValid(c.Node)) c.Node.VisibilityRangeEnd = c.BaseDistance * Reach + c.Pad;
        ApplyDither();
    }

    public void SweepAnimations(Vector3 camera)
    {
        foreach (var a in _animated)
        {
            float range = a.BaseDistance * Reach + a.Pad + RenderRange.Hysteresis;
            bool near = a.Origin.DistanceSquaredTo(camera) <= range * range;
            if (a.Active == near || !IsInstanceValid(a.Player)) continue;
            a.Active = near;
            a.Player.Active = near;
        }
    }

    private static ArrayOccluder3D? OccluderFor(KeyInfo info)
    {
        if (info.OccluderTried) return info.Occluder;
        info.OccluderTried = true;
        var mesh = info.Mesh!;
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            if (!Occludes(mesh.SurfaceGetMaterial(s))) continue;
            using var arrays = mesh.SurfaceGetArrays(s);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var surfaceIndices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            int first = vertices.Count;
            vertices.AddRange(verts);
            if (surfaceIndices.Length > 0)
                foreach (int i in surfaceIndices) indices.Add(first + i);
            else
                for (int i = 0; i < verts.Length; i++) indices.Add(first + i);
            if (indices.Count / 3 > MaxOccluderTriangles) return null;
        }
        if (indices.Count == 0) return null;
        info.Occluder = new ArrayOccluder3D();
        info.Occluder.SetArrays(vertices.ToArray(), indices.ToArray());
        return info.Occluder;
    }

    private static bool Occludes(Material? material) =>
        material is BaseMaterial3D m
        && m.Transparency == BaseMaterial3D.TransparencyEnum.Disabled
        && m.BlendMode == BaseMaterial3D.BlendModeEnum.Mix
        && m.BillboardMode == BaseMaterial3D.BillboardModeEnum.Disabled
        && m.DepthDrawMode != BaseMaterial3D.DepthDrawModeEnum.Disabled
        && !m.NoDepthTest;

    private void AddOccluders()
    {
        if (_occluding.Count == 0) return;
        var root = new Node3D { Name = "Occluders" };
        AddChild(root);
        foreach (var (info, xform) in _occluding)
            root.AddChild(new OccluderInstance3D { Occluder = info.Occluder, Transform = xform });
    }

    private void Dither(KeyInfo info)
    {
        foreach (var mesh in info.Meshes)
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (mesh.SurfaceGetMaterial(s) is not BaseMaterial3D material) continue;
                if (!_owned.Contains(material))
                {
                    material = (BaseMaterial3D)material.Duplicate();
                    _owned.Add(material);
                    mesh.SurfaceSetMaterial(s, material);
                }
                material.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
                SetDither(material);
                _dithered.Add(material);
                info.Dithered = true;
            }
    }

    private void SetDither(BaseMaterial3D material)
    {
        float start = SmallCullDist * Reach;
        material.DistanceFadeMaxDistance = start;
        material.DistanceFadeMinDistance = start + DitherBand;
    }

    private void ApplyDither()
    {
        foreach (var material in _dithered)
            SetDither(material);
    }

    private void ConfigureMaterials(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh }) ConfigureMaterials(mesh);
        foreach (Node child in node.Kids())
            ConfigureMaterials(child);
    }

    private void ConfigureMaterials(Mesh mesh)
    {
        for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
        {
            var current = mesh.SurfaceGetMaterial(surface);
            if (current is BaseMaterial3D faded)
                faded.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.Disabled;
            if (current is not StandardMaterial3D imported)
                continue;
            string name = imported.ResourceName;
            int marker = name.LastIndexOf(KoMarker, StringComparison.Ordinal);
            if (marker < 0)
                continue;
            int flagsAt = marker + KoMarker.Length;
            int sourceMarker = name.IndexOf(SourceMarker, flagsAt, StringComparison.Ordinal);
            int sourceAt = sourceMarker + SourceMarker.Length;
            int destMarker = sourceMarker < 0 ? -1 : name.IndexOf(DestMarker, sourceAt, StringComparison.Ordinal);
            int destAt = destMarker + DestMarker.Length;
            int animMarker = destMarker < 0 ? -1 : name.IndexOf(AnimMarker, destAt, StringComparison.Ordinal);
            int destEnd = animMarker < 0 ? name.Length : animMarker;
            if (sourceMarker < 0 || destMarker < 0 ||
                !uint.TryParse(name.AsSpan(flagsAt, sourceMarker - flagsAt),
                    System.Globalization.NumberStyles.HexNumber, null, out uint flags) ||
                !int.TryParse(name.AsSpan(sourceAt, destMarker - sourceAt), out int srcBlend) ||
                !int.TryParse(name.AsSpan(destAt, destEnd - destAt), out int destBlend))
                continue;

            var material = (StandardMaterial3D)imported.Duplicate();
            _owned.Add(material);
            material.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
            bool alphaBlend = (flags & FlagAlphaBlend) != 0;
            bool additive = srcBlend == BlendOne && destBlend == BlendOne;
            bool noZWrite = (flags & FlagNoZWrite) != 0;
            // An additive surface has no opaque interior for a depth pre-pass to stand for (FX_CONTINUATION_HANDOFF §4r).
            if (alphaBlend)
                material.Transparency = noZWrite || additive
                    ? BaseMaterial3D.TransparencyEnum.Alpha
                    : BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass;
            if (additive)
            {
                material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
                material.DisableFog = true;
            }
            if ((flags & FlagTwoSided) != 0)
                material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            if ((flags & FlagBillboard) != 0)
                material.BillboardMode = BaseMaterial3D.BillboardModeEnum.FixedY;
            if ((flags & FlagNearest) != 0)
                material.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
            if ((flags & FlagNoLight) != 0)
                material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            if (noZWrite)
                material.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
            if ((flags & FlagNoZTest) != 0)
                material.NoDepthTest = true;

            var (fps, frameCount) = KoTextureAnim.Parse(name, destAt);
            if (fps > 0f) KoTextureAnim.Register(material, fps, frameCount);

            mesh.SurfaceSetMaterial(surface, material);
        }
    }

    private static bool RequiresCompleteScene(Node node)
    {
        int meshCount = 0;
        bool pivotedMesh = false;
        void Visit(Node current)
        {
            if (current is MeshInstance3D mi)
            {
                meshCount++;
                if (!mi.Position.IsEqualApprox(Vector3.Zero))
                    pivotedMesh = true;
            }
            foreach (Node child in current.Kids())
                Visit(child);
        }
        Visit(node);
        return meshCount > 1 || pivotedMesh;
    }

    private static Aabb SceneBounds(Node3D root)
    {
        Aabb? total = null;
        void Visit(Node node, Transform3D parent)
        {
            var xform = node is Node3D spatial ? parent * spatial.Transform : parent;
            if (node is MeshInstance3D { Mesh: { } mesh })
            {
                var box = xform * mesh.GetAabb();
                total = total?.Merge(box) ?? box;
            }
            foreach (Node child in node.Kids())
                Visit(child, xform);
        }
        foreach (Node child in root.Kids())
            Visit(child, Transform3D.Identity);
        return total ?? new Aabb();
    }

    private static Mesh? FindFirstMesh(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh }) return mesh;
        foreach (Node child in node.Kids())
            if (FindFirstMesh(child) is { } found) return found;
        return null;
    }
}
