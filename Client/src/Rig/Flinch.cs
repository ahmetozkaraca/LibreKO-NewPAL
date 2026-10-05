using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace LibreKO;

public sealed partial class Flinch : SkeletonModifier3D
{
    private static readonly string[] LegRoots = { "LeftHip", "RightHip" };

    private static readonly ConditionalWeakTable<Animation, Dictionary<string, Quaternion>> FirstPoses = new();

    private bool[] _upper = System.Array.Empty<bool>();
    private string[] _boneNames = System.Array.Empty<string>();
    private int[] _bones = System.Array.Empty<int>();
    private Quaternion[] _target = System.Array.Empty<Quaternion>();
    private int _count;
    private int _clip = -1;
    private ulong _startMsec;
    private double _ramp;
    private Skeleton3D _skeleton = null!;
    private Node _holder = null!;
    private bool _parkQueued;

    public static Flinch? Attach(Node3D body)
    {
        var skel = FindSkeleton(body);
        if (skel == null) return null;
        var upper = UpperMask(skel, out int room);
        if (upper == null) return null;
        var holder = new Node { Name = "flinch_idle" };
        skel.AddChild(holder);
        var layer = new Flinch
        {
            Name = "flinch",
            Active = false,
            _upper = upper,
            _bones = new int[room],
            _target = new Quaternion[room],
            _skeleton = skel,
            _holder = holder,
        };
        holder.AddChild(layer);
        return layer;
    }

    public int PoseBones => _count;

    public float Weight
    {
        get
        {
            if (!Active || _ramp <= 0.0) return 0f;
            double t = Elapsed;
            return Mathf.Clamp((float)(t < _ramp ? t / _ramp : 2.0 - t / _ramp), 0f, 1f);
        }
    }

    private double Elapsed => (Time.GetTicksMsec() - _startMsec) / 1000.0;

    public void Play(int clipIndex, Animation clip, double blend)
    {
        if (Active && clipIndex == _clip) return;
        var skel = GodotObject.IsInstanceValid(_skeleton) ? _skeleton : null;
        if (skel == null || clip.GetTrackCount() == 0) return;
        var poses = FirstPosesOf(clip);
        if (_boneNames.Length != _upper.Length) _boneNames = UpperBoneNames(skel, _upper);

        _count = 0;
        for (int bone = 0; bone < _upper.Length && _count < _bones.Length; bone++)
        {
            if (!_upper[bone] || !poses.TryGetValue(_boneNames[bone], out var pose)) continue;
            _bones[_count] = bone;
            _target[_count] = pose;
            _count++;
        }
        if (_count == 0) return;

        _clip = clipIndex;
        _startMsec = Time.GetTicksMsec();
        _ramp = ActionClip.Hold(0.0, blend) * 0.5;
        Active = true;
        Engage(skel);
    }

    private void Engage(Skeleton3D skel)
    {
        _parkQueued = false;
        if (GetParent() == skel) return;
        GetParent()?.RemoveChild(this);
        skel.AddChild(this);
    }

    private void Park()
    {
        if (!_parkQueued) return;
        _parkQueued = false;
        if (Active || !GodotObject.IsInstanceValid(_skeleton) || !GodotObject.IsInstanceValid(_holder)) return;
        if (GetParent() != _skeleton) return;
        _skeleton.RemoveChild(this);
        _holder.AddChild(this);
    }

    public void Stop()
    {
        Active = false;
        _clip = -1;
        if (_parkQueued || !GodotObject.IsInstanceValid(_skeleton) || GetParent() != _skeleton) return;
        _parkQueued = true;
        Callable.From(Park).CallDeferred();
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        using var scope = Perf.Measure(Perf.Section.Flinch);
        var skel = GetSkeleton();
        if (skel == null || _count == 0 || _ramp <= 0.0 || Elapsed >= _ramp * 2.0) { Stop(); return; }
        float w = Weight;
        if (w <= 0f) return;
        for (int i = 0; i < _count; i++)
            skel.SetBonePoseRotation(_bones[i], skel.GetBonePoseRotation(_bones[i]).Slerp(_target[i], w));
    }

    private static Dictionary<string, Quaternion> FirstPosesOf(Animation clip)
    {
        if (FirstPoses.TryGetValue(clip, out var cached)) return cached;
        var poses = new Dictionary<string, Quaternion>(StringComparer.Ordinal);
        string node = clip.TrackGetPath(0).GetConcatenatedNames();
        for (int track = 0; track < clip.GetTrackCount(); track++)
        {
            if (clip.TrackGetType(track) != Animation.TrackType.Rotation3D) continue;
            var path = clip.TrackGetPath(track);
            if (path.GetConcatenatedNames() != node) continue;
            poses.TryAdd(path.GetConcatenatedSubNames(), clip.RotationTrackInterpolate(track, 0.0).Normalized());
        }
        FirstPoses.AddOrUpdate(clip, poses);
        return poses;
    }

    private static string[] UpperBoneNames(Skeleton3D skel, bool[] upper)
    {
        var names = new string[upper.Length];
        for (int bone = 0; bone < upper.Length; bone++)
            names[bone] = upper[bone] ? skel.GetBoneName(bone) : "";
        return names;
    }

    private static bool[]? UpperMask(Skeleton3D skel, out int count)
    {
        count = 0;
        int bones = skel.GetBoneCount();
        if (bones <= 1) return null;

        var lower = new bool[bones];
        bool legs = false;
        foreach (string root in LegRoots)
        {
            int leg = skel.FindBone(root);
            if (leg < 0) continue;
            legs = true;
            for (int b = 0; b < bones; b++)
                if (b == leg || Descends(skel, b, leg)) lower[b] = true;
        }
        if (!legs) return null;

        var upper = new bool[bones];
        for (int b = 0; b < bones; b++)
        {
            if (lower[b] || skel.GetBoneParent(b) < 0) continue;
            upper[b] = true;
            count++;
        }
        return count > 0 ? upper : null;
    }

    private static bool Descends(Skeleton3D skel, int bone, int root)
    {
        for (int p = skel.GetBoneParent(bone); p >= 0; p = skel.GetBoneParent(p))
            if (p == root) return true;
        return false;
    }

    private static Skeleton3D? FindSkeleton(Node n)
    {
        if (n is Skeleton3D s) return s;
        foreach (var c in n.Kids())
            if (FindSkeleton(c) is { } found) return found;
        return null;
    }
}
