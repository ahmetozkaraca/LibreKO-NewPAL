using System;
using Godot;

namespace LibreKO.Crowd;

public struct CrowdBounds
{
    public const float Pad = 8f;
    public const float ShrinkSlack = 2f * Pad;

    private Vector3 _min;
    private Vector3 _max;
    private bool _any;

    public readonly bool Empty => !_any;

    public void Add(Vector3 center, float reach)
    {
        var r = new Vector3(reach, reach, reach);
        if (!_any)
        {
            _min = center - r;
            _max = center + r;
            _any = true;
            return;
        }
        _min = _min.Min(center - r);
        _max = _max.Max(center + r);
    }

    public readonly Aabb Tight => new(_min, _max - _min);

    public readonly Aabb Padded
    {
        get
        {
            var pad = new Vector3(Pad, Pad, Pad);
            return new Aabb(_min - pad, _max - _min + 2f * pad);
        }
    }

    public static bool RefitDue(int index, int frame, int interval) => (index + frame) % interval == 0;

    public static bool NeedsUpdate(Aabb current, Aabb tight)
    {
        if (!current.Encloses(tight)) return true;
        var slack = current.Size - tight.Size;
        return Math.Max(slack.X, Math.Max(slack.Y, slack.Z)) > ShrinkSlack;
    }
}
