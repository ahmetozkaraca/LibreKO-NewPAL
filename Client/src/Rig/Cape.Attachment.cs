using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class Cape : MeshInstance3D
{
    private readonly record struct PinInfluence(int Bone, Vector3 Point, float Weight);
    private readonly record struct AttachmentVertex(Vector3 Point, PinInfluence[] Influences);
    private int _attachmentFallbacks;
    internal int AttachmentFallbacks => _attachmentFallbacks;
    private PinInfluence[][] _pinBindings = Array.Empty<PinInfluence[]>();
    private Vector3[] _pins = Array.Empty<Vector3>(), _oldPins = Array.Empty<Vector3>(), _stepPins = Array.Empty<Vector3>();

    private void FitAttachment(Node root, Vector3 neck)
    {
        var vertices = new List<AttachmentVertex>();
        var triangles = new List<int>();
        var binding = new List<PinInfluence>();
        var frame = new Transform3D(_restBasis, neck);
        var fromFrame = frame.AffineInverse();
        var toFrame = fromFrame * _skel.GlobalTransform.AffineInverse();
        void Collect(Node node)
        {
            if (node is Cape or BoneAttachment3D or FxInstance or FxWeaponGlow or ItemShineDriver) return;
            if (node is MeshInstance3D { Mesh: { } mesh, Visible: true } instance)
            {
                var transform = toFrame * instance.GlobalTransform;
                var skin = instance.Skin is { } bound ? BindingOf(bound) : null;
                foreach (var surface in SurfacesOf(mesh))
                {
                    var positions = surface.Positions;
                    var bones = surface.Bones;
                    var weights = surface.Weights;
                    int influences = positions.Length > 0 ? bones.Length / positions.Length : 0;
                    int start = vertices.Count;
                    for (int i = 0; i < positions.Length; i++)
                    {
                        binding.Clear();
                        if (skin != null)
                            for (int j = 0; j < influences; j++)
                            {
                                int at = i * influences + j;
                                if (weights[at] <= 0) continue;
                                int bind = bones[at];
                                int bone = bind < skin.Bones.Length ? skin.Bones[bind] : -1;
                                if (bone < 0) continue;
                                binding.Add(new PinInfluence(bone, skin.Poses[bind] * positions[i], weights[at]));
                            }
                        var restPoint = transform * positions[i];
                        if (binding.Count > 0)
                        {
                            restPoint = Vector3.Zero;
                            foreach (var influence in binding)
                                restPoint += (BoneRest(influence.Bone) * influence.Point) * influence.Weight;
                            restPoint = fromFrame * restPoint;
                        }
                        vertices.Add(new AttachmentVertex(restPoint, binding.ToArray()));
                    }
                    if (surface.Indices.Length > 0) foreach (int index in surface.Indices) triangles.Add(start + index);
                    else for (int i = 0; i < positions.Length; i++) triangles.Add(start + i);
                }
            }
            foreach (var child in node.GetChildren()) Collect(child);
        }
        Collect(root);
        FitCollar(vertices, triangles);
        FitFeet(vertices, frame);
        _pinBindings = new PinInfluence[_nc][];
        _pins = new Vector3[_nc]; _oldPins = new Vector3[_nc]; _stepPins = new Vector3[_nc];
        _attachmentFallbacks = 0;
        float width = 0.20f * _rigScale;
        if (_upArmL >= 0 && _upArmR >= 0)
            width = BoneRest(_upArmL).Origin.DistanceTo(BoneRest(_upArmR).Origin) * 0.43f;
        for (int col = 0; col < _nc; col++)
        {
            float side = 1 - 2 * col / (_nc - 1f);
            var point = new Vector3(side * width, (0.025f - 0.045f * Mathf.Abs(side)) * _rigScale, -0.1f * _rigScale);
            float back = float.PositiveInfinity, bestU = 0, bestV = 0;
            int best = -1;
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                var a = vertices[triangles[i]].Point;
                var ab = vertices[triangles[i + 1]].Point - a;
                var ac = vertices[triangles[i + 2]].Point - a;
                float det = ab.X * ac.Y - ab.Y * ac.X;
                if (Mathf.Abs(det) < 1e-9f) continue;
                var d = point - a;
                float u = (d.X * ac.Y - d.Y * ac.X) / det;
                float v = (ab.X * d.Y - ab.Y * d.X) / det;
                if (u < 0 || v < 0 || u + v > 1) continue;
                float z = a.Z + ab.Z * u + ac.Z * v;
                if (z <= 0.02f * _rigScale && z >= -0.35f * _rigScale && z < back)
                { back = z; best = i; bestU = u; bestV = v; }
            }
            var bindings = new List<PinInfluence>();
            if (best >= 0)
            {
                point.Z = back - 0.008f * _rigScale;
                for (int vertex = 0; vertex < 3; vertex++)
                {
                    float weight = vertex == 0 ? 1 - bestU - bestV : vertex == 1 ? bestU : bestV;
                    foreach (var influence in vertices[triangles[best + vertex]].Influences)
                    {
                        var rest = BoneRest(influence.Bone);
                        var clearance = rest.Basis.Inverse() * (-_restBasis.Z * 0.008f * _rigScale);
                        bindings.Add(influence with { Point = influence.Point + clearance, Weight = influence.Weight * weight });
                    }
                }
            }
            if (bindings.Count == 0)
            {
                _attachmentFallbacks++;
                bindings.Add(new PinInfluence(_rideBone, BoneRest(_rideBone).AffineInverse() * (frame * point), 1));
            }
            _pinBindings[col] = bindings.ToArray();
            var offset = point - _rest[col];
            for (int row = 0; row < _nr; row++)
            {
                int i = row * _nc + col;
                float weight = 1 - Mathf.SmoothStep(0, 0.35f * _rigScale, -_rest[i].Y);
                _rest[i] += offset * weight;
            }
        }
    }

    private void FitFeet(List<AttachmentVertex> vertices, Transform3D frame)
    {
        _boneBoxes.Clear();
        foreach (int bone in new[] { _ftLegL, _ftLegR })
        {
            if (bone < 0) continue;
            var rest = BoneRest(bone);
            var footFrame = new Transform3D(_restBasis, rest.Origin);
            var inverse = footFrame.AffineInverse();
            var min = Vector3.One * float.PositiveInfinity;
            var max = Vector3.One * float.NegativeInfinity;
            foreach (var vertex in vertices)
            {
                float weight = 0;
                foreach (var influence in vertex.Influences)
                    if (influence.Bone == bone) weight += influence.Weight;
                var point = inverse * (frame * vertex.Point);
                if (weight < 0.25f || point.Y > 0.09f * _rigScale) continue;
                min = min.Min(point); max = max.Max(point);
            }
            if (!min.IsFinite()) continue;
            _boneBoxes.Add(new WeaponBox
            {
                Bone = bone, SliceAxis = -1,
                Local = rest.AffineInverse() * footFrame * new Transform3D(Basis.Identity, (min + max) * 0.5f),
                Half = (max - min) * 0.5f + Vector3.One * (0.025f * _rigScale),
            });
        }
    }

    private void UpdatePins()
    {
        for (int col = 0; col < _nc; col++)
        {
            var point = Vector3.Zero;
            foreach (var influence in _pinBindings[col])
                point += (Pose(influence.Bone) * influence.Point) * influence.Weight;
            _pins[col] = _skelWorld * point;
        }
    }
}
