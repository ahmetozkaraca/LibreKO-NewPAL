using System;
using System.Collections.Generic;

namespace LibreKO.Crowd;

public readonly record struct ClipSpec(int Key, double Length, bool Loops);

public readonly record struct MotionSample(ClipSpec A, double TimeA, ClipSpec B, double TimeB, float WeightB)
{
    public bool Blending => WeightB > 0f;
}

public sealed class CrowdAnimator
{
    public const int NoClip = -1;

    private static readonly ClipSpec Empty = new(NoClip, 0, false);

    private readonly Queue<ClipSpec> _queue = new();
    private ClipSpec _current = Empty;
    private double _start;
    private ClipSpec _previous = Empty;
    private double _previousStart;
    private double _blendStart;
    private double _blendTime;
    private float _blendFrom;

    public double DefaultBlend { get; set; }
    public ClipSpec Assigned => _current;
    public int LastLoop { get; private set; } = NoClip;
    public int Plays { get; private set; }

    public bool Playing(double now) => _current.Key != NoClip && (_current.Loops || now - _start < _current.Length);

    public int Current(double now) => Playing(now) ? _current.Key : NoClip;

    public double Position(double now) => PositionOf(_current, _start, now);

    public void Play(ClipSpec clip, double blend, double now)
    {
        Settle(now);
        _queue.Clear();
        Start(clip, blend, now);
    }

    public void Queue(ClipSpec clip) => _queue.Enqueue(clip);

    public IEnumerable<ClipSpec> Queued => _queue;

    public void MarkLoop(int key) => LastLoop = key;

    public void Skip(double seconds)
    {
        _start -= seconds;
        _previousStart -= seconds;
        _blendStart -= seconds;
    }

    public void Restore(ClipSpec clip, double position, IEnumerable<ClipSpec> queued, int lastLoop, double now)
    {
        _queue.Clear();
        foreach (var q in queued) _queue.Enqueue(q);
        _current = clip;
        _start = now - Math.Max(0, position);
        _previous = Empty;
        _blendTime = 0;
        LastLoop = lastLoop;
    }

    public void Settle(double now)
    {
        while (_current.Key != NoClip && !_current.Loops && _queue.Count > 0)
        {
            double end = _start + _current.Length;
            if (now < end) return;
            Start(_queue.Dequeue(), DefaultBlend, end);
        }
    }

    public MotionSample Sample(double now)
    {
        Settle(now);
        float weight = PreviousWeight(now);
        return new MotionSample(_current, PositionOf(_current, _start, now),
                                weight > 0f ? _previous : Empty, PositionOf(_previous, _previousStart, now), weight);
    }

    private void Start(ClipSpec clip, double blend, double now)
    {
        bool same = clip.Key == _current.Key && clip.Key != NoClip;
        bool ended = same && !_current.Loops && now - _start >= _current.Length;
        if (same && !ended)
        {
            _current = clip;
            return;
        }
        if (_current.Key != NoClip && blend > 0)
        {
            float remaining = PreviousWeight(now);
            _previous = _current;
            _previousStart = _start;
            _blendStart = now;
            _blendTime = blend;
            _blendFrom = 1f - remaining;
        }
        else
        {
            _previous = Empty;
            _blendTime = 0;
        }
        _current = clip;
        _start = now;
        Plays++;
    }

    private float PreviousWeight(double now)
    {
        if (_previous.Key == NoClip || _blendTime <= 0) return 0f;
        double left = 1.0 - (now - _blendStart) / _blendTime;
        return left <= 0 ? 0f : (float)(left * _blendFrom);
    }

    private static double PositionOf(ClipSpec clip, double start, double now)
    {
        if (clip.Key == NoClip) return 0;
        double t = Math.Max(0, now - start);
        if (clip.Loops) return clip.Length > 0 ? t % clip.Length : 0;
        return Math.Min(t, clip.Length);
    }
}
