using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using LibreKO.Crowd;

namespace LibreKO;

public partial class World
{
    private const string CrowdShader = "crowd/crowd_skin";
    private const int SkinnedPart = -1;
    private const int StaticPart = -2;
    private const float NameLift = 0.35f;
    private const int WeaponGlowGeneric = 5;
    private const float CrowdBlendScissor = 0.5f;
    private const int BakesAdoptedPerFrame = 1;
    private const int NoGlow = 0;
    private const int NoShine = 0;

    private static readonly StringName AlbedoTextureParam = new("albedo_texture");
    private static readonly StringName AlbedoColorParam = new("albedo_color");
    private static readonly StringName UseTextureParam = new("use_texture");
    private static readonly StringName AlphaScissorParam = new("alpha_scissor");
    private static readonly StringName RoughnessParam = new("roughness");
    private static readonly StringName MetallicParam = new("metallic");
    private static readonly StringName UvScaleParam = new("uv_scale");
    private static readonly StringName UvOffsetParam = new("uv_offset");
    private static readonly StringName PoseTextureParam = new("pose_texture");
    private static readonly StringName BindTextureParam = new("bind_texture");
    private static readonly StringName BonesParam = new("bones");
    private static readonly StringName RowsPerBlockParam = new("rows_per_block");
    private static readonly StringName RigidBoneParam = new("rigid_bone");
    private static readonly StringName RigidOffsetParam = new("rigid_offset");

    private static readonly uint PlainLook = CrowdPacking.Param(Colors.White, NoShine, NoGlow);

    private static readonly string[] WeaponGlowElements = { "fire", "ice", "lighting", "poison" };

    private readonly record struct CrowdPart(Mesh Mesh, Skin? Skin, Transform3D Base, int Bone);

    private readonly record struct CrowdBucketKey(CrowdModel Model, Mesh Mesh, Skin? Skin, int Bone, Transform3D Base);

    private sealed class CrowdModel
    {
        public required string Path { get; init; }
        public required AnimClips Clips { get; init; }
        public required Transform3D SkeletonBase { get; init; }
        public required Dictionary<int, CrowdPart> Parts { get; init; }
        public required Aabb Bounds { get; init; }
        public required float TopY { get; init; }
        public required RigSource Source { get; init; }
        public required bool Player { get; init; }
        public uint BakeKey;
        public readonly Dictionary<string, ClipSpec> Specs = new(StringComparer.Ordinal);
        public readonly List<string> Names = new();
        public readonly List<int> BakedClip = new();
        public readonly Dictionary<Skin, ImageTexture> Binds = new();
        public ImageTexture? SkinlessBinds;
        public Task<(BakedModel? Model, Image? Pose, int RowsPerBlock)>? Baking;
        public bool Sampling;
        public BakedModel? Baked;
        public int[]? WeaponBoneTable;
        public ImageTexture? Pose;
        public int RowsPerBlock;
        public bool Failed;

        public bool Ready => Baked != null && Pose != null;

        public FramePick Pick(ClipSpec spec, double time) =>
            spec.Key < 0 || Baked == null ? default : Baked.Pick(BakedClip[spec.Key], time, spec.Length, spec.Loops);

        public int WeaponBone(WeaponHand hand) =>
            Baked == null ? WeaponBones.NoBone : (WeaponBoneTable ??= WeaponBones.Table(Baked.BoneNames, Baked.Parents))[(int)hand];
    }

    private readonly record struct WeaponMesh(Mesh Mesh, Transform3D Local);

    private static readonly Dictionary<string, CrowdModel?> CrowdModels = new();
    private static readonly Dictionary<string, WeaponMesh[]> CrowdWeaponMeshes = new();
    private readonly Dictionary<CrowdBucketKey, int> _crowdBucketIds = new();
    private readonly Dictionary<int, CrowdBucketKey> _crowdBucketKeys = new();
    private readonly List<(int Bucket, uint Param)> _lookScratch = new();
    private readonly Dictionary<int, (Mesh Mesh, Skin? Skin, int ItemId)> _crowdCostume = new();

    private CrowdModel? CrowdModelFor(string scenePath, PackedScene scene, bool npc)
    {
        if (CrowdModels.TryGetValue(scenePath, out var known)) return known;
        var model = BuildCrowdModel(scenePath, scene, player: !npc);
        CrowdModels[scenePath] = model;
        if (model != null) StartBake(model);
        return model;
    }

    private static CrowdModel? BuildCrowdModel(string scenePath, PackedScene scene, bool player)
    {
        var inst = scene.Instantiate<Node3D>();
        try
        {
            PrepareScene(scene, inst);
            if (inst.FindFirst<AnimationPlayer>() is not { } anim || inst.FindFirst<Skeleton3D>() is not { } skeleton)
                return null;
            if (!anim.HasAnimationLibrary(DefaultLibrary)) return null;
            var library = anim.GetAnimationLibrary(DefaultLibrary);
            var clips = LibraryClips(library, scenePath.GetBaseName() + AnimMetaSuffix, BodyClipUse);

            var turn = new Transform3D(Basis.FromEuler(new Vector3(0f, Mathf.Pi, 0f)), Vector3.Zero);
            var parts = new Dictionary<int, CrowdPart>();
            Aabb? bounds = null;
            int next = 0;
            foreach (var mi in inst.FindAll<MeshInstance3D>())
            {
                if (mi.Mesh == null) continue;
                int index = PartNodeIndex(mi.Name);
                if (index < 0) index = BodyPartSlots + next++;
                var (bone, relative) = PartAnchor(mi, inst);
                if (bone == SkinnedPart && mi.Skin == null && !HasBones(mi.Mesh)) bone = StaticPart;
                var part = new CrowdPart(mi.Mesh, mi.Skin, bone >= 0 ? relative : turn * relative, bone);
                parts[index] = part;
                var box = (bone >= 0 ? turn * relative : part.Base) * mi.Mesh.GetAabb();
                bounds = bounds.HasValue ? bounds.Value.Merge(box) : box;
            }
            if (parts.Count == 0) return null;

            var names = new List<string>();
            foreach (string name in library.GetAnimationList())
                if (!IsTwin(name)) names.Add(name);
            if (names.Count == 0) return null;
            var model = new CrowdModel
            {
                Path = scenePath,
                Clips = clips,
                SkeletonBase = turn * RelativeTo(skeleton, inst),
                Parts = parts,
                Bounds = bounds ?? new Aabb(),
                TopY = ModelTopY(inst),
                Source = CrowdBaker.Extract(skeleton, library, names),
                Player = player,
            };
            foreach (string name in library.GetAnimationList())
            {
                var clip = library.GetAnimation(name);
                int baked = names.IndexOf(BaseClipName(name));
                if (baked < 0) continue;
                model.Specs[name] = new ClipSpec(model.Names.Count, clip.Length, clip.LoopMode != Animation.LoopModeEnum.None);
                model.Names.Add(name);
                model.BakedClip.Add(baked);
            }
            return model;
        }
        finally
        {
            inst.Free();
        }
    }

    private static bool IsTwin(string name) =>
        name.EndsWith(OnceSuffix, StringComparison.Ordinal) || name.EndsWith(LoopSuffix, StringComparison.Ordinal);

    private static string BaseClipName(string name) =>
        IsTwin(name) ? name[..^(name.EndsWith(OnceSuffix, StringComparison.Ordinal) ? OnceSuffix.Length : LoopSuffix.Length)]
                     : name;

    private static bool HasBones(Mesh mesh) =>
        mesh is ArrayMesh array && array.GetSurfaceCount() > 0
        && (array.SurfaceGetFormat(0) & Mesh.ArrayFormat.FormatBones) != 0;

    private static (int Bone, Transform3D Relative) PartAnchor(MeshInstance3D mi, Node root)
    {
        var relative = Transform3D.Identity;
        for (Node? n = mi; n != null && n != root; n = n.GetParent())
        {
            if (n is BoneAttachment3D attach) return (attach.BoneIdx, relative);
            if (n is Node3D n3) relative = n3.Transform * relative;
        }
        return (SkinnedPart, relative);
    }

    private static Transform3D RelativeTo(Node3D node, Node root)
    {
        var relative = Transform3D.Identity;
        for (Node? n = node; n != null && n != root; n = n.GetParent())
            if (n is Node3D n3) relative = n3.Transform * relative;
        return relative;
    }

    private static void StartBake(CrowdModel model)
    {
        string path = model.Path;
        uint key = model.BakeKey = CrowdBaker.CacheKey(path, model.Source);
        model.Baking = Task.Run(() =>
        {
            var baked = CrowdBaker.LoadCached(path, key);
            if (baked == null) return ((BakedModel?)null, (Image?)null, 0);
            var (pose, rows) = CrowdBaker.PoseImage(baked);
            return ((BakedModel?)baked, (Image?)pose, rows);
        });
    }

    private static void StartSampling(CrowdModel model)
    {
        var source = CrowdBaker.Detached(model.Source);
        string path = model.Path;
        uint key = model.BakeKey;
        model.Sampling = true;
        model.Baking = Task.Run(() =>
        {
            var baked = CrowdBaker.Bake(source);
            CrowdBaker.SaveCached(path, key, baked);
            var (pose, rows) = CrowdBaker.PoseImage(baked);
            return ((BakedModel?)baked, (Image?)pose, rows);
        });
    }

    private void PollCrowdBakes()
    {
        int adopted = 0;
        foreach (var model in CrowdModels.Values)
        {
            if (adopted >= BakesAdoptedPerFrame) return;
            if (model?.Baking is not { IsCompleted: true } task) continue;
            model.Baking = null;
            if (!task.IsCompletedSuccessfully)
            {
                model.Failed = true;
                GD.PushWarning($"[crowd] bake failed for {model.Path}: {task.Exception?.GetBaseException().Message}");
                continue;
            }
            var (baked, pose, rows) = task.Result;
            if (baked == null || pose == null)
            {
                if (model.Sampling) model.Failed = true;
                else StartSampling(model);
                continue;
            }
            model.Baked = baked;
            model.Pose = ImageTexture.CreateFromImage(pose);
            model.RowsPerBlock = rows;
            QueueRigWarm(model.Path, flinch: model.Player);
            adopted++;
        }
    }

    private void CollectCrowdLook(Ent e, List<(int Bucket, uint Param)> into)
    {
        var model = e.CrowdModel!;
        uint plain = PlainLook;
        if (e.IsNpc)
        {
            foreach (var part in model.Parts.Values) into.Add((CrowdBucket(model, part), plain));
        }
        else
        {
            if (!_partsLoaded) { _partsIndex = LoadPartsIndex(); _partsLoaded = true; }
            _crowdCostume.Clear();
            var costume = CostumeLook.Dress(e.Gear, e.HelmetHidden, ArmorResource,
                (part, resource, itemId) => CrowdCostumePiece(part, itemId, resource, e.Race));
            foreach (var (index, part) in model.Parts)
            {
                var look = CrowdPartLook(e, index, part, costume);
                if (look.Part is { } worn) into.Add((CrowdBucket(model, worn), look.Param));
            }
        }
        CollectCrowdWeapons(e, model, into);
    }

    private bool CrowdCostumePiece(int part, int itemId, int resource, int race)
    {
        if (ArmorMesh(itemId, resource, race) is not { } mesh) return false;
        _crowdCostume[part] = (mesh.Mesh, mesh.Skin, itemId);
        return true;
    }

    private (CrowdPart? Part, uint Param) CrowdPartLook(Ent e, int index, CrowdPart fallback, HashSet<int> costume)
    {
        uint plain = PlainLook;
        if (_partsIndex == null) return (fallback, plain);
        if (_crowdCostume.TryGetValue(index, out var piece))
            return (fallback with { Mesh = piece.Mesh, Skin = piece.Skin },
                    CrowdPacking.Param(Colors.White, ItemShine.LevelFor(piece.ItemId), NoGlow));
        bool helmet = costume.Contains(CostumeLook.HeadPart)
                      || !e.HelmetHidden && e.Gear.Length > HelmetGearIndex && e.Gear[HelmetGearIndex] > 0;
        if (index == FacePart && FacePartStem(e.Race, e.Face) is { } face
            && PartMesh(PartPath(CharacterPartDir, face)) is { } faceMesh)
            return (fallback with { Mesh = faceMesh.Mesh, Skin = faceMesh.Skin }, plain);
        if (index == HairPart && !helmet && HairPartStem(e.Race, HairCode.StyleOf(e.Hair)) is { } hair
            && PartMesh(PartPath(CharacterPartDir, hair)) is { } hairMesh)
            return (fallback with { Mesh = hairMesh.Mesh, Skin = hairMesh.Skin },
                    CrowdPacking.Param(HairCode.TintOf(e.Hair) ?? Colors.White, NoShine, NoGlow));
        foreach (var (gi, pn) in ArmorSlotToPart)
        {
            if (pn != index || gi >= e.Gear.Length || e.Gear[gi] <= 0) continue;
            if (e.HelmetHidden && gi == HelmetGearIndex) continue;
            if (ArmorMesh(e.Gear[gi], ArmorResource(e.Gear[gi]), e.Race) is { } armor)
                return (fallback with { Mesh = armor.Mesh, Skin = armor.Skin },
                        CrowdPacking.Param(Colors.White, ItemShine.LevelFor(e.Gear[gi]), NoGlow));
        }
        return (fallback, plain);
    }

    private void CollectCrowdWeapons(Ent e, CrowdModel model, List<(int Bucket, uint Param)> into)
    {
        if (e.Gear.Length == 0 || e.NpcType == NpcTypes.FixedPose || NoWeaponNpcIds.Contains(e.NpcId)) return;
        _weaponIndex ??= LoadWeaponIndex();
        if (_weaponIndex.Count == 0 || model.Baked == null) return;
        foreach (int slot in WeaponGearSlots)
        {
            if (WeaponScenePath(e.Gear, slot, out var w) is not { } path || WeaponMeshes(path) is not { } meshes) continue;
            int bone = model.WeaponBone(WeaponBones.HandOf(slot == InventoryConstants.VisRightHand, e.Gear[slot]));
            if (bone < 0) continue;
            var grip = new Transform3D(new Basis(w.Quat).Scaled(w.Scale), w.Pos);
            uint param = CrowdPacking.Param(Colors.White, ItemShine.LevelFor(e.Gear[slot]), WeaponGlowKind(e.Gear[slot]));
            foreach (var mesh in meshes)
                into.Add((CrowdBucket(model, new CrowdPart(mesh.Mesh, null, grip * mesh.Local, bone)), param));
        }
    }

    private int WeaponGlowKind(int itemId)
    {
        if (!_glowLoaded) { LoadWeaponGlow(); _glowLoaded = true; }
        if (!TryResolveWeaponGlow(itemId, out _, out _)) return NoGlow;
        return WeaponElement(itemId) is { } element ? Array.IndexOf(WeaponGlowElements, element) + 1 : WeaponGlowGeneric;
    }

    private WeaponMesh[]? WeaponMeshes(string path)
    {
        if (CrowdWeaponMeshes.TryGetValue(path, out var cached)) return cached;
        if (SceneNow(path) is not { } scene) return null;
        var inst = scene.Instantiate<Node3D>();
        PrepareScene(scene, inst);
        var meshes = new List<WeaponMesh>();
        foreach (var mi in inst.FindAll<MeshInstance3D>())
            if (mi.Mesh != null) meshes.Add(new WeaponMesh(mi.Mesh, RelativeTo(mi, inst)));
        inst.Free();
        var result = meshes.ToArray();
        CrowdWeaponMeshes[path] = result;
        return result;
    }

    private int CrowdBucket(CrowdModel model, CrowdPart part)
    {
        var key = new CrowdBucketKey(model, part.Mesh, part.Skin, part.Bone, part.Base);
        if (_crowdBucketIds.TryGetValue(key, out int id)) return id;
        var bind = part.Bone == SkinnedPart ? BindTexture(model, part.Skin) : null;
        int surfaces = part.Mesh.GetSurfaceCount();
        var materials = new Material[surfaces];
        for (int s = 0; s < surfaces; s++) materials[s] = CrowdMaterial(model, part, bind, part.Mesh.SurfaceGetMaterial(s));
        var local = part.Bone >= 0 ? model.SkeletonBase : part.Base;
        id = _crowd!.AddBucket(part.Mesh, materials, local);
        _crowdBucketIds[key] = id;
        _crowdBucketKeys[id] = key;
        return id;
    }

    private static ShaderMaterial CrowdMaterial(CrowdModel model, CrowdPart part, ImageTexture? bind, Material? source)
    {
        var m = Shaders.Material(CrowdShader);
        if (source is BaseMaterial3D standard)
        {
            m.SetShaderParameter(AlbedoTextureParam, standard.AlbedoTexture);
            m.SetShaderParameter(UseTextureParam, standard.AlbedoTexture != null);
            m.SetShaderParameter(AlbedoColorParam, standard.AlbedoColor);
            m.SetShaderParameter(RoughnessParam, standard.Roughness);
            m.SetShaderParameter(MetallicParam, standard.Metallic);
            m.SetShaderParameter(UvScaleParam, standard.Uv1Scale);
            m.SetShaderParameter(UvOffsetParam, standard.Uv1Offset);
            m.SetShaderParameter(AlphaScissorParam, standard.Transparency switch
            {
                BaseMaterial3D.TransparencyEnum.Disabled => 0f,
                BaseMaterial3D.TransparencyEnum.AlphaScissor => standard.AlphaScissorThreshold,
                _ => CrowdBlendScissor,
            });
        }
        else m.SetShaderParameter(UseTextureParam, false);
        m.SetShaderParameter(PoseTextureParam, model.Pose!);
        if (bind != null) m.SetShaderParameter(BindTextureParam, bind);
        m.SetShaderParameter(BonesParam, model.Baked!.BoneCount);
        m.SetShaderParameter(RowsPerBlockParam, model.RowsPerBlock);
        m.SetShaderParameter(RigidBoneParam, part.Bone);
        if (part.Bone >= 0) m.SetShaderParameter(RigidOffsetParam, new Projection(part.Base));
        return m;
    }

    private static ImageTexture BindTexture(CrowdModel model, Skin? skin)
    {
        var baked = model.Baked!;
        if (skin == null)
        {
            if (model.SkinlessBinds != null) return model.SkinlessBinds;
            var restBinds = new List<(int, Transform3D)>(baked.BoneCount);
            var order = BonePose.ParentsFirst(baked.Parents);
            var rest = new Transform3D[baked.BoneCount];
            var globals = new Transform3D[baked.BoneCount];
            for (int i = 0; i < rest.Length; i++) rest[i] = model.Source.Rests[i];
            BonePose.Compose(order, baked.Parents, rest, globals);
            for (int i = 0; i < globals.Length; i++) restBinds.Add((i, globals[i].AffineInverse()));
            return model.SkinlessBinds = CrowdBaker.BindTexture(restBinds);
        }
        if (model.Binds.TryGetValue(skin, out var known)) return known;
        var binds = new List<(int, Transform3D)>(skin.GetBindCount());
        for (int i = 0; i < skin.GetBindCount(); i++)
        {
            string name = skin.GetBindName(i);
            int bone = name.Length > 0 ? baked.BoneIndex(name) : skin.GetBindBone(i);
            binds.Add((Math.Max(bone, 0), skin.GetBindPose(i)));
        }
        var texture = CrowdBaker.BindTexture(binds);
        model.Binds[skin] = texture;
        return texture;
    }

    private (Mesh Mesh, Skin? Skin)? PartMesh(string resPath)
    {
        if (!_partCache.TryGetValue(resPath, out var c))
        {
            Mesh? m = null; Skin? sk = null;
            if (SceneNow(resPath) is { } scene)
            {
                var inst = scene.Instantiate<Node3D>();
                var src = inst.FindFirst<MeshInstance3D>();
                if (src?.Mesh != null)
                {
                    m = src.Mesh; sk = SkinShare.Canonical(src.Skin);
                    src.ForceDoubleSided();
                }
                inst.Free();
            }
            c = (m, sk);
            _partCache[resPath] = c;
        }
        return c.Mesh == null ? null : (c.Mesh, c.Skin);
    }
}
