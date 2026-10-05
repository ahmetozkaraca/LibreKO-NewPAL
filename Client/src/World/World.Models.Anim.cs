using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace LibreKO;

public partial class World
{
    private const string ModelNodeName = "Model";
    private const string AnimMetaSuffix = ".anim.json";
    private const string OnceSuffix = "@once";
    private const string LoopSuffix = "@loop";
    private const int BreathProbeMaxKind = 200;
    private static readonly int[] BreathProbeWeights = { 0, 1000 };
    private static readonly int[] LocomotionSlots = { 0, 1, 2, 3 };
    private static readonly string[] LocomotionStates = { IdleState, WalkState, RunState, WalkReverseState };
    private static readonly StringName DefaultLibrary = new("");
    private const float ModelTurnDegrees = 180f;
    private const string IdleState = "idle";
    private const string WalkState = "walk";
    private const string RunState = "run";
    private const string WalkReverseState = "walk_reverse";
    private const string SitState = "sit";
    private const int NoSlot = -1;

    internal static readonly string[] PreviewIdleClips = { "basic", "breath", "base", "stand", "wait", "idle" };

    private sealed class AnimClips
    {
        public readonly Dictionary<int, AnimMeta> ByIndex = new();
        public readonly Dictionary<string, AnimMeta> ByName = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> OnceTwin = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> LoopTwin = new(StringComparer.Ordinal);

        public string Looped(string name) => LoopTwin.TryGetValue(name, out var twin) ? twin : name;

        public string Once(string name) => OnceTwin.TryGetValue(name, out var twin) ? twin : name;
    }

    private sealed class AnimTrack
    {
        public AnimTrack(AnimClips clips) => Clips = clips;

        public AnimClips Clips { get; }
        public string Playing = "";
        public string Loop = "";
        public int Plays;
    }

    private static readonly ConditionalWeakTable<AnimationLibrary, AnimClips> PreparedLibraries = new();
    private static readonly ConditionalWeakTable<AnimationPlayer, AnimTrack> AnimTracks = new();
    private static readonly ConditionalWeakTable<PackedScene, string> PreparedScenes = new();

    private static ClipUse? _bodyClipUse;
    private static ClipUse? _wingClipUse;

    private (Node3D body, AnimationPlayer? anim) MakeAnimatedEntity(PackedScene scene, string name, float scale)
    {
        if (scale <= 0f) scale = 1f;
        var body = new Node3D();
        var (visual, anim) = MakeRig(scene, scale);
        body.AddChild(visual);
        body.AddChild(NameLabel(name, ModelTopY(visual) * scale + NameLift));
        return (body, anim);
    }

    private static (Node3D Visual, AnimationPlayer? Anim) MakeRig(PackedScene scene, float scale)
    {
        if (scale <= 0f) scale = 1f;
        var visual = new Node3D { Name = ModelNodeName, Scale = new Vector3(scale, scale, scale) };
        var inst = scene.Instantiate<Node3D>();
        inst.RotationDegrees = new Vector3(0, ModelTurnDegrees, 0);
        visual.AddChild(inst);
        PrepareScene(scene, inst);
        SkinShare.ShareUnder(inst);

        var anim = FindFirst<AnimationPlayer>(inst);
        if (anim != null)
            BindAnimations(anim, scene.ResourcePath.GetBaseName() + AnimMetaSuffix, BodyClipUse);
        return (visual, anim);
    }

    private static void PrepareScene(PackedScene scene, Node instance)
    {
        if (PreparedScenes.TryGetValue(scene, out _)) return;
        instance.ForceDoubleSided();
        PreparedScenes.Add(scene, scene.ResourcePath);
    }

    internal static void BindBodyAnimations(AnimationPlayer anim, string scenePath) =>
        BindAnimations(anim, scenePath.GetBaseName() + AnimMetaSuffix, BodyClipUse);

    private static void BindAnimations(AnimationPlayer anim, string metaPath, ClipUse use)
    {
        var clips = anim.HasAnimationLibrary(DefaultLibrary)
            ? LibraryClips(anim.GetAnimationLibrary(DefaultLibrary), metaPath, use)
            : new AnimClips();
        AnimTracks.AddOrUpdate(anim, new AnimTrack(clips));
    }

    private static void ForgetAnimations(AnimationPlayer? anim)
    {
        if (anim != null) AnimTracks.Remove(anim);
    }

    private static AnimTrack? TrackOf(AnimationPlayer anim) =>
        AnimTracks.TryGetValue(anim, out var track) ? track : null;

    private static AnimClips LibraryClips(AnimationLibrary library, string metaPath, ClipUse use)
    {
        if (PreparedLibraries.TryGetValue(library, out var prepared)) return prepared;
        var clips = ReadAnimClips(library, metaPath);
        PrepareLibrary(library, clips, use);
        PreparedLibraries.Add(library, clips);
        return clips;
    }

    private static AnimClips ReadAnimClips(AnimationLibrary library, string path)
    {
        var clips = new AnimClips();
        using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (f == null) return clips;
        var root = Json.ParseString(f.GetAsText()).AsGodotDictionary();
        if (!root.TryGetValue("animations", out var av) || av.VariantType != Variant.Type.Array) return clips;
        foreach (var v in av.AsGodotArray())
        {
            var e = v.AsGodotDictionary();
            if (!e.TryGetValue("index", out var iv) || !e.TryGetValue("exported", out var nv)
                || nv.VariantType != Variant.Type.String) continue;
            string name = nv.AsString();
            if (name.Length == 0 || !library.HasAnimation(name)) continue;
            var meta = new AnimMeta
            {
                Name = name,
                Start = MetaFloat(e, "start"),
                End = MetaFloat(e, "end"),
                Fps = Mathf.Max(0.001f, MetaFloat(e, "fps", 30f)),
                Blend = Mathf.Clamp(MetaFloat(e, "blend"), 0f, 1f),
                Strike0 = MetaFloat(e, "strike0"),
                Strike1 = MetaFloat(e, "strike1"),
                Sound0 = MetaFloat(e, "sound0"),
                Sound1 = MetaFloat(e, "sound1"),
                TraceStart = MetaFloat(e, "plugTraceStart"),
                TraceEnd = MetaFloat(e, "plugTraceEnd"),
            };
            clips.ByIndex[iv.AsInt32()] = meta;
            clips.ByName[name] = meta;
        }
        return clips;
    }

    private static void PrepareLibrary(AnimationLibrary library, AnimClips clips, ClipUse use)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in library.GetAnimationList()) names.Add(name);
        var byIndex = new Dictionary<int, string>();
        foreach (var (index, meta) in clips.ByIndex) byIndex[index] = meta.Name;
        var plan = ClipPlan.For(names, byIndex, use);

        foreach (string name in names)
        {
            bool loop = plan.Looping.Contains(name);
            ConfigureClip(library.GetAnimation(name), loop, holdPose: !loop, ActionBlendOf(clips, name));
        }
        foreach (string name in plan.OnceTwins)
            clips.OnceTwin[name] = AddTwin(library, clips, name, OnceSuffix, loop: false);
        foreach (string name in plan.LoopTwins)
            clips.LoopTwin[name] = AddTwin(library, clips, name, LoopSuffix, loop: true);
    }

    private static string AddTwin(AnimationLibrary library, AnimClips clips, string name, string suffix, bool loop)
    {
        string twinName = name + suffix;
        if (!library.HasAnimation(twinName))
        {
            var twin = (Animation)library.GetAnimation(name).Duplicate();
            ConfigureClip(twin, loop, holdPose: true, ActionBlendOf(clips, name));
            library.AddAnimation(twinName, twin);
        }
        if (clips.ByName.TryGetValue(name, out var meta)) clips.ByName[twinName] = meta;
        return twinName;
    }

    private static void ConfigureClip(Animation clip, bool loop, bool holdPose, double blend)
    {
        var mode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
        if (clip.LoopMode != mode) clip.LoopMode = mode;
        if (holdPose && ActionClip.IsStaticPose(clip.Length)) clip.Length = (float)ActionClip.Hold(clip.Length, blend);
    }

    private static double ActionBlendOf(AnimClips clips, string name) =>
        clips.ByName.TryGetValue(name, out var meta) ? meta.Blend : ActionClip.DefaultBlend;

    private static ClipUse BodyClipUse => _bodyClipUse ??= new ClipUse
    {
        LoopSlots = [.. LocomotionSlots, .. BreathSlots()],
        LoopNames =
        [
            .. IdleClips, .. WalkClips, .. RunClips, .. WalkReverseClips, .. SitClips, .. PreviewIdleClips,
            .. SwordIdleClips, .. DaggerIdleClips, .. DualIdleClips, .. TwoHandIdleClips, .. BluntIdleClips,
            .. TwoBluntIdleClips, .. AxeIdleClips, .. SpearIdleClips, .. PolearmIdleClips, .. BowIdleClips,
            .. CrossbowIdleClips, .. StaffIdleClips, .. JamadarIdleClips, .. UnarmedIdleClips,
        ],
        LoopsAlsoPlayOnce = true,
        HoldSlots = [MiningClip, FishingWaitClip],
        HoldNames = [.. MiningClips, .. FishingWaitClips],
    };

    private static ClipUse WingClipUse => _wingClipUse ??= new ClipUse
    {
        LoopSlots = [WingAnimSlot.Run, WingAnimSlot.Breath, WingAnimSlot.Hit, WingAnimSlot.Attack, WingAnimSlot.Sit],
        OnceSlots = [WingAnimSlot.Die, WingAnimSlot.Breath],
    };

    private static int[] BreathSlots()
    {
        var slots = new SortedSet<int>();
        for (int right = WeaponAnimation.NoItem; right <= BreathProbeMaxKind; right++)
            for (int left = WeaponAnimation.NoItem; left <= BreathProbeMaxKind; left++)
                foreach (int weight in BreathProbeWeights)
                    slots.Add(WeaponAnimation.BreathBase(right, left, weight));
        return [.. slots];
    }

    private interface IClipDeck
    {
        AnimClips? Clips { get; }
        string Current { get; }
        bool CurrentLoops { get; }
        string LastLoop { get; }
        bool Has(string name);
        string? NameAt(int index);
        string PlayTracked(string name, double blend, bool loop);
        double? Length(string name);
        void Queue(string name, double blend);
    }

    private readonly struct PlayerDeck : IClipDeck
    {
        private readonly AnimationPlayer _anim;

        public PlayerDeck(AnimationPlayer anim) => _anim = anim;

        public AnimClips? Clips => TrackOf(_anim)?.Clips;

        public string Current => _anim.CurrentAnimation;

        public bool CurrentLoops
        {
            get
            {
                string current = Current;
                return current.Length > 0 && _anim.GetAnimation(current) is { LoopMode: not Animation.LoopModeEnum.None };
            }
        }

        public string LastLoop => TrackOf(_anim)?.Loop ?? "";

        public bool Has(string name) => _anim.HasAnimation(name);

        public string? NameAt(int index)
        {
            var list = _anim.GetAnimationList();
            return index > 0 && index < list.Length ? list[index].ToString() : null;
        }

        public string PlayTracked(string name, double blend, bool loop) => World.PlayTracked(_anim, name, blend, loop);

        public double? Length(string name) => _anim.GetAnimation(name)?.Length;

        public void Queue(string name, double blend)
        {
            if (_anim.PlaybackDefaultBlendTime != blend) _anim.PlaybackDefaultBlendTime = blend;
            _anim.Queue(name);
        }
    }

    private static string? AnimationNameAt(AnimationPlayer anim, int sourceIndex) =>
        AnimationNameAt(new PlayerDeck(anim), sourceIndex);

    private static string? AnimationNameAt<T>(T deck, int sourceIndex) where T : IClipDeck =>
        deck.Clips is { } clips
            ? clips.ByIndex.TryGetValue(sourceIndex, out var exact) ? exact.Name : null
            : deck.NameAt(sourceIndex);

    private static AnimMeta? AnimationMetaAt(AnimationPlayer anim, int sourceIndex) =>
        AnimationMetaAt(new PlayerDeck(anim), sourceIndex);

    private static AnimMeta? AnimationMetaAt<T>(T deck, int sourceIndex) where T : IClipDeck =>
        deck.Clips is { } clips && clips.ByIndex.TryGetValue(sourceIndex, out var meta) ? meta : null;

    private static AnimMeta? AnimationMetaFor(AnimationPlayer anim, string name) =>
        AnimationMetaFor(new PlayerDeck(anim), name);

    private static AnimMeta? AnimationMetaFor<T>(T deck, string name) where T : IClipDeck =>
        deck.Clips is { } clips && clips.ByName.TryGetValue(name, out var meta) ? meta : null;

    internal static bool TraceWindow(AnimationPlayer anim, string clip,
                                     out float t0, out float t1, out float fps)
    {
        t0 = t1 = -1f;
        fps = 30f;
        if (AnimationMetaFor(anim, clip) is not { } meta) return false;
        t0 = meta.TraceStartTime;
        t1 = meta.TraceEndTime;
        fps = meta.Fps;
        return t0 >= 0f && t1 > t0 && fps > 0f;
    }

    private static float MetaFloat(Godot.Collections.Dictionary d, string key, float fallback = 0f) =>
        d.TryGetValue(key, out var value) && value.VariantType != Variant.Type.Nil
            ? (float)value.AsDouble() : fallback;

    private static string PlayTracked(AnimationPlayer anim, string name, double blend, bool loop)
    {
        var track = TrackOf(anim);
        string play = track == null ? name : loop ? track.Clips.Looped(name) : track.Clips.Once(name);
        anim.Play(play, blend);
        if (track != null)
        {
            track.Playing = play;
            track.Plays++;
            if (loop) track.Loop = play;
        }
        return play;
    }

    private static string[] StanceIdleClips(int[]? gear)
    {
        var (kind, leftKind, _) = HandLoadout(gear);
        if (WeaponAnimation.IsOneHandBlade(kind) && WeaponAnimation.IsOneHandBlade(leftKind))
            return DualIdleClips;
        if (kind == WeaponAnimation.Crossbow) return CrossbowIdleClips;
        if (leftKind is WeaponAnimation.Bow or WeaponAnimation.LongBow
            || kind is WeaponAnimation.Bow or WeaponAnimation.LongBow) return BowIdleClips;
        return kind switch
        {
            WeaponAnimation.NoItem or 0 => UnarmedIdleClips,
            11 => DaggerIdleClips,
            22 => TwoHandIdleClips,
            21 => SwordIdleClips,
            31 or 32 => AxeIdleClips,
            41 or 181 => BluntIdleClips,
            42 => TwoBluntIdleClips,
            51 => SpearIdleClips,
            52 => PolearmIdleClips,
            110 => StaffIdleClips,
            140 => JamadarIdleClips,
            _ => IdleClips,
        };
    }

    private static string[] ClipsFor(string state) =>
        state == RunState ? RunClips
        : state == WalkState ? WalkClips
        : state == WalkReverseState ? WalkReverseClips
        : state == SitState ? SitClips
        : IdleClips;

    private static void PlayClip(Ent e, string state, double now)
    {
        if (e.Clip == state) return;
        if (state == SitState && e.Hover != null && e.Anim != null)
        {
            PlayClipOn(new PlayerDeck(e.Anim), ref e.Clip, WingSitLocomotion, e.Hover.Loop, NoSlot);
            return;
        }
        bool stance = !e.IsNpc && state == IdleState && (e.CombatStance || now < e.CombatStanceUntil);
        string[]? idle = stance ? StanceIdleClips(e.Gear) : null;
        int idleSlot = stance ? StanceIdleSlot(e.Gear) : NoSlot;
        if (e.Anim != null) PlayClipOn(new PlayerDeck(e.Anim), ref e.Clip, state, idle, idleSlot);
        else if (CrowdDeckOf(e, now) is { } deck) PlayClipOn(deck, ref e.Clip, state, idle, idleSlot);
    }

    private static void PlayClipOn(
        AnimationPlayer? anim, ref string? clip, string state, string[]? idleOverride = null,
        int idleSlot = -1)
    {
        if (anim != null) PlayClipOn(new PlayerDeck(anim), ref clip, state, idleOverride, idleSlot);
    }

    private static void PlayClipOn<T>(T deck, ref string? clip, string state, string[]? idleOverride, int idleSlot)
        where T : IClipDeck
    {
        if (clip == state) return;
        string[] requested = idleOverride ?? ClipsFor(state);
        string? name = null;
        if (idleOverride != null)
        {
            if (idleSlot >= 0) name = AnimationNameAt(deck, idleSlot);
            name ??= Pick(deck, requested);
        }
        if (name == null && LocomotionSlot(state) is var slot && slot >= 0)
            name = AnimationNameAt(deck, slot);
        name ??= Pick(deck, requested) ?? AnimationNameAt(deck, 0) ?? Pick(deck, idleOverride ?? IdleClips);
        if (name == null || !deck.Has(name)) return;

        deck.PlayTracked(name, AnimationMetaFor(deck, name)?.Blend ?? AnimBlend, loop: true);
        clip = state;
    }

    private static string? Pick(AnimationPlayer ap, string[] names) => Pick(new PlayerDeck(ap), names);

    private static string? Pick<T>(T deck, string[] names) where T : IClipDeck
    {
        foreach (var n in names) if (deck.Has(n)) return n;
        return null;
    }

    private static int LocomotionSlot(string state)
    {
        int at = Array.IndexOf(LocomotionStates, state);
        return at < 0 ? NoSlot : LocomotionSlots[at];
    }
}
