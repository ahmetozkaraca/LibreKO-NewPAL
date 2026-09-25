using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class Cape : MeshInstance3D
{
    private const string PinNodeName = "cape_pin";

    private static readonly List<Cape> Live = new();
    private static readonly Dictionary<Node3D, Cape> ByBody = new(ReferenceEqualityComparer.Instance);
    private static readonly List<ClothCandidate> Candidates = new();
    private static readonly LibreKO.Domain.TopK Ranked = new();
    private static bool[] _chosen = Array.Empty<bool>();
    private static Vector3 _cameraAt;

    public static bool ScheduleDue { get; private set; }

    private BoneAttachment3D? _pin;
    private bool _simulating = true;
    private Transform3D _skelWorld;
    private Transform3D[] _pose = Array.Empty<Transform3D>();
    private int[] _poseFrame = Array.Empty<int>();
    private int _frame;

    public static Cape? On(Node3D body)
    {
        return ByBody.TryGetValue(body, out var cape) && IsInstanceValid(cape) && !cape.IsQueuedForDeletion() ? cape : null;
    }

    public static void Schedule(Vector3 camera)
    {
        ScheduleDue = false;
        _cameraAt = camera;
        Candidates.Clear();
        foreach (var cape in Live)
        {
            bool eligible = cape.Schedulable();
            float distanceSq = eligible ? cape._bodyRoot.GlobalPosition.DistanceSquaredTo(camera) : float.MaxValue;
            Candidates.Add(new ClothCandidate(distanceSq, eligible, cape._simulating, cape._highDetail));
        }
        if (_chosen.Length < Candidates.Count) _chosen = new bool[Candidates.Count];
        CapeBudget.Choose(Candidates, CrowdSettings.SimulatedCapes, _chosen, Ranked);
        for (int i = 0; i < Candidates.Count; i++)
            if (IsInstanceValid(Live[i]) && !Live[i].IsQueuedForDeletion()) Live[i].SetSimulated(_chosen[i]);
    }

    public void Remove()
    {
        if (_pin != null && IsInstanceValid(_pin)) _pin.QueueFree();
        QueueFree();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationPredelete) return;
        Live.Remove(this);
        if (ByBody.TryGetValue(_bodyRoot, out var owner) && owner == this) ByBody.Remove(_bodyRoot);
    }

    private bool Schedulable() =>
        IsInstanceValid(this) && !IsQueuedForDeletion() && IsInstanceValid(_bodyRoot) && IsInstanceValid(_skel)
        && _rest.Length > 0 && IsVisibleInTree() && _visibility.IsOnScreen();

    private void Register()
    {
        Live.Add(this);
        ByBody[_bodyRoot] = this;
        ScheduleDue = true;
        Freeze();
    }

    private void SetSimulated(bool simulate)
    {
        if (simulate == _simulating) return;
        if (simulate)
        {
            if (GetParent() != _bodyRoot) Reparent(_bodyRoot, false);
            TopLevel = true;
            _simulating = true;
            SetProcess(true);
        }
        else Freeze();
    }

    private void Freeze()
    {
        _simulating = false;
        SetProcess(false);
        _renderOrigin = Vector3.Zero;
        SmoothSurface(_rest);
        Upload(_surfacePos);
        _frozen = true;
        _primed = false;
        if (_dbg != null) _dbg.Visible = false;
        if (_pin == null || !IsInstanceValid(_pin))
        {
            _pin = new BoneAttachment3D { Name = PinNodeName };
            _skel.AddChild(_pin);
            _pin.BoneIdx = _rideBone;
        }
        TopLevel = false;
        if (GetParent() != _pin) Reparent(_pin, false);
        Transform = _anchorLocal;
    }

    private void BeginPoseFrame()
    {
        _frame++;
        _skelWorld = _skel.GlobalTransform;
    }

    private Transform3D Pose(int bone)
    {
        if (_poseFrame[bone] != _frame)
        {
            _pose[bone] = _skel.GetBoneGlobalPose(bone);
            _poseFrame[bone] = _frame;
        }
        return _pose[bone];
    }
}
