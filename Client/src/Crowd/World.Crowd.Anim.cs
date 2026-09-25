using System.Collections.Generic;
using Godot;
using LibreKO.Crowd;

namespace LibreKO;

public partial class World
{
    private static readonly List<ClipSpec> QueuedScratch = new();

    private readonly struct CrowdDeck : IClipDeck
    {
        private readonly CrowdAnimator _motion;
        private readonly CrowdModel _model;
        private readonly double _now;

        public CrowdDeck(CrowdAnimator motion, CrowdModel model, double now)
        {
            _motion = motion;
            _model = model;
            _now = now;
        }

        public AnimClips? Clips => _model.Clips;

        public string Current => _motion.Current(_now) is var key && key >= 0 ? _model.Names[key] : "";

        public bool CurrentLoops => _motion.Current(_now) >= 0 && _motion.Assigned.Loops;

        public string LastLoop => _motion.LastLoop >= 0 ? _model.Names[_motion.LastLoop] : "";

        public bool Has(string name) => _model.Specs.ContainsKey(name);

        public string? NameAt(int index) => null;

        public string PlayTracked(string name, double blend, bool loop)
        {
            string play = loop ? _model.Clips.Looped(name) : _model.Clips.Once(name);
            if (!_model.Specs.TryGetValue(play, out var spec)) return play;
            _motion.Play(spec, blend, _now);
            if (loop) _motion.MarkLoop(spec.Key);
            return play;
        }

        public double? Length(string name) => _model.Specs.TryGetValue(name, out var spec) ? spec.Length : null;

        public void Queue(string name, double blend)
        {
            if (!_model.Specs.TryGetValue(name, out var spec)) return;
            _motion.DefaultBlend = blend;
            _motion.Queue(spec);
        }
    }

    private static CrowdDeck? CrowdDeckOf(Ent e, double now) =>
        e.CrowdModel is { Ready: true } model && e.Rig == null && e.Anim == null
            ? new CrowdDeck(e.Motion, model, now)
            : null;

    private static void SyncRigFromMotion(AnimationPlayer anim, Ent e, double now)
    {
        var model = e.CrowdModel!;
        var track = TrackOf(anim);
        var assigned = e.Motion.Assigned;
        if (assigned.Key >= 0 && model.Names[assigned.Key] is var name && anim.HasAnimation(name))
        {
            anim.Play(name, 0);
            anim.Seek(e.Motion.Position(now), true);
            if (track != null) track.Playing = name;
            if (anim.PlaybackDefaultBlendTime != e.Motion.DefaultBlend) anim.PlaybackDefaultBlendTime = e.Motion.DefaultBlend;
            foreach (var queued in e.Motion.Queued)
                if (anim.HasAnimation(model.Names[queued.Key])) anim.Queue(model.Names[queued.Key]);
        }
        if (track != null && e.Motion.LastLoop >= 0) track.Loop = model.Names[e.Motion.LastLoop];
    }

    private static void SyncMotionFromRig(AnimationPlayer anim, Ent e, double now)
    {
        var model = e.CrowdModel!;
        string name = anim.AssignedAnimation;
        if (!model.Specs.TryGetValue(name, out var spec)) return;
        QueuedScratch.Clear();
        foreach (string queued in anim.GetQueue())
            if (model.Specs.TryGetValue(queued, out var next)) QueuedScratch.Add(next);
        int lastLoop = TrackOf(anim) is { Loop.Length: > 0 } track && model.Specs.TryGetValue(track.Loop, out var loop)
            ? loop.Key : CrowdAnimator.NoClip;
        e.Motion.DefaultBlend = anim.PlaybackDefaultBlendTime;
        e.Motion.Restore(spec, anim.CurrentAnimationPosition, QueuedScratch, lastLoop, now);
    }
}
