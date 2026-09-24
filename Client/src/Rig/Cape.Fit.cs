using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using Godot;

namespace LibreKO;

public partial class Cape : MeshInstance3D
{
    private const int FitCacheCap = 64;

    private sealed record SurfaceData(Vector3[] Positions, int[] Indices, int[] Bones, float[] Weights);

    private sealed record SkinBinding(int SkeletonBones, int[] Bones, Transform3D[] Poses);

    private sealed class DrapeFit
    {
        public float[]? Fitted;
        public float Aspect;
        public float[] LimbRadius = Array.Empty<float>();
        public float[] LimbTipRadius = Array.Empty<float>();
        public float[] LimbWidth = Array.Empty<float>();
        public Vector3[] Rest = Array.Empty<Vector3>();
        public AttachmentVertex[] CollarVertices = Array.Empty<AttachmentVertex>();
        public int[] CollarIndices = Array.Empty<int>();
        public int[] CollarBoneIds = Array.Empty<int>();
        public WeaponBox[] FootBoxes = Array.Empty<WeaponBox>();
        public PinInfluence[][] PinBindings = Array.Empty<PinInfluence[]>();
        public int AttachmentFallbacks;
    }

    private static readonly ConditionalWeakTable<Mesh, SurfaceData[]> Surfaces = new();
    private static readonly ConditionalWeakTable<Skin, SkinBinding> SkinBindings = new();
    private static readonly Dictionary<string, DrapeFit> Fits = new();

    private Transform3D[] _boneRest = Array.Empty<Transform3D>();
    private Basis[] _restFix = Array.Empty<Basis>();

    private static SurfaceData[] SurfacesOf(Mesh mesh)
    {
        if (Surfaces.TryGetValue(mesh, out var cached)) return cached;
        var surfaces = new SurfaceData[mesh.GetSurfaceCount()];
        for (int s = 0; s < surfaces.Length; s++)
        {
            using var arrays = mesh.SurfaceGetArrays(s);
            surfaces[s] = arrays.Count <= (int)Mesh.ArrayType.Index
                ? new SurfaceData(Array.Empty<Vector3>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<float>())
                : new SurfaceData(
                    arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(),
                    arrays[(int)Mesh.ArrayType.Index].AsInt32Array(),
                    arrays[(int)Mesh.ArrayType.Bones].AsInt32Array(),
                    arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array());
        }
        Surfaces.AddOrUpdate(mesh, surfaces);
        return surfaces;
    }

    private SkinBinding BindingOf(Skin skin)
    {
        int skeletonBones = _skel.GetBoneCount();
        if (SkinBindings.TryGetValue(skin, out var cached) && cached.SkeletonBones == skeletonBones) return cached;
        int count = skin.GetBindCount();
        var bones = new int[count];
        var poses = new Transform3D[count];
        for (int bind = 0; bind < count; bind++)
        {
            var name = skin.GetBindName(bind);
            bones[bind] = name.IsEmpty ? skin.GetBindBone(bind) : _skel.FindBone(name);
            poses[bind] = skin.GetBindPose(bind);
        }
        var binding = new SkinBinding(skeletonBones, bones, poses);
        SkinBindings.AddOrUpdate(skin, binding);
        return binding;
    }

    private Transform3D BoneRest(int bone) =>
        bone >= 0 && bone < _boneRest.Length ? _boneRest[bone] : Transform3D.Identity;

    private void CacheBoneRests()
    {
        int count = _skel.GetBoneCount();
        _boneRest = new Transform3D[count];
        _restFix = new Basis[count];
        for (int bone = 0; bone < count; bone++)
        {
            _boneRest[bone] = _skel.GetBoneGlobalRest(bone);
            _restFix[bone] = _boneRest[bone].Basis.Inverse() * _restBasis;
        }
        if (_pose.Length == count) return;
        _pose = new Transform3D[count];
        _poseFrame = new int[count];
    }

    private string FitKey(Node root, bool highDetail)
    {
        var key = new StringBuilder();
        key.Append(_race).Append('|').Append(_family).Append('|').Append(highDetail);
        void Walk(Node node)
        {
            if (node is Cape or BoneAttachment3D or FxInstance or FxWeaponGlow or ItemShineDriver) return;
            if (node is MeshInstance3D { Mesh: { } mesh, Visible: true } instance)
                key.Append('|').Append(mesh.GetInstanceId()).Append(':').Append(instance.Skin?.GetInstanceId() ?? 0);
            foreach (var child in node.GetChildren()) Walk(child);
        }
        Walk(root);
        return key.ToString();
    }

    private void StoreFit(string key)
    {
        if (Fits.Count >= FitCacheCap) Fits.Clear();
        var boxes = new WeaponBox[_boneBoxes.Count];
        for (int i = 0; i < boxes.Length; i++) boxes[i] = _boneBoxes[i].Copy();
        Fits[key] = new DrapeFit
        {
            Fitted = _fitted,
            Aspect = _aspect,
            LimbRadius = (float[])_limbRadius.Clone(),
            LimbTipRadius = (float[])_limbTipRadius.Clone(),
            LimbWidth = (float[])_limbWidth.Clone(),
            Rest = _rest,
            CollarVertices = _collarVertices,
            CollarIndices = _collarIndices,
            CollarBoneIds = _collarBoneIds,
            FootBoxes = boxes,
            PinBindings = _pinBindings,
            AttachmentFallbacks = _attachmentFallbacks,
        };
    }

    private void RestoreMeasure(DrapeFit fit)
    {
        _fitted = fit.Fitted;
        _aspect = fit.Aspect;
        fit.LimbRadius.CopyTo(_limbRadius, 0);
        fit.LimbTipRadius.CopyTo(_limbTipRadius, 0);
        fit.LimbWidth.CopyTo(_limbWidth, 0);
    }

    private void RestoreDrape(DrapeFit fit)
    {
        _rest = fit.Rest;
        _collarVertices = fit.CollarVertices;
        _collarIndices = fit.CollarIndices;
        _collarBoneIds = fit.CollarBoneIds;
        SizeCollar();
        _boneBoxes.Clear();
        foreach (var box in fit.FootBoxes) _boneBoxes.Add(box.Copy());
        _pinBindings = fit.PinBindings;
        _pins = new Vector3[_nc];
        _oldPins = new Vector3[_nc];
        _stepPins = new Vector3[_nc];
        _attachmentFallbacks = fit.AttachmentFallbacks;
    }
}
