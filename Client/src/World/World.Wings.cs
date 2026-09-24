using System.Collections.Generic;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private const string WingNodePrefix = "wing_";
    private const float WingKurianScale = 1.1f;
    private const float WingRunSpeedScale = 1.35f;
    private const int WingDefaultBone = 2;
    private const int WingKurianBoneDefault = 44;
    private const int WingSlotCount = 4;

    private static readonly int[] WingSuppressedZones =
        { 37, 38, 39, 45, 57, 58, 59, 60, 76, 85, 86, 89 };

    private static class WingAnimSlot
    {
        public const int Run = 0;
        public const int Breath = 1;
        public const int Hit = 2;
        public const int Attack = 3;
        public const int Sit = 4;
        public const int Die = 5;
    }

    internal static class WingState
    {
        public const string Run = "run";
        public const string Breath = "breath";
        public const string Attack = "attack";
        public const string Die = "die";
    }

    private readonly record struct WingPart(string Stem, int Bone, int Slot);

    private static Dictionary<int, WingPart>? _wingIndex;
    private static int _wingKurianBone = WingKurianBoneDefault;
    private AnimationPlayer?[] _selfWingAnims = new AnimationPlayer?[WingSlotCount];
    private readonly string?[] _selfWingClips = new string?[WingSlotCount];

    private static bool IsKurianRace(int race) => race == 6 || race == 14;

    internal static AnimationPlayer?[] AttachWings(Node3D body, int[]? gear, int race, int zone,
                                                  bool enableShine = true,
                                                  System.Func<string, PackedScene?>? scenes = null)
    {
        var anims = new AnimationPlayer?[WingSlotCount];
        var skel = FindFirst<Skeleton3D>(body);
        if (skel == null) return anims;
        foreach (var old in skel.GetChildren())
            if (old is BoneAttachment3D ba
                && ba.Name.ToString().StartsWith(WingNodePrefix, System.StringComparison.Ordinal))
            {
                ForgetAnimations(FindFirst<AnimationPlayer>(ba));
                skel.RemoveChild(ba);
                ba.QueueFree();
            }

        if (!WingsShownIn(gear, zone))
        {
            if (enableShine) ItemShineLight.Refresh(body);
            return anims;
        }

        _wingIndex ??= LoadWingIndex();
        bool kurian = IsKurianRace(race);
        for (int i = InventoryConstants.VisCosWing;
             i <= InventoryConstants.VisCosEmblem && i < gear!.Length; i++)
        {
            if (gear[i] <= 0 || !_wingIndex.TryGetValue(gear[i], out var part)) continue;
            if (part.Slot < 0 || part.Slot >= WingSlotCount || anims[part.Slot] != null) continue;

            if ((scenes ?? LoadScene)(WingScenePath(part)) is not { } scene) continue;
            int bone = kurian ? _wingKurianBone : part.Bone;
            if (bone < 0 || bone >= skel.GetBoneCount()) bone = part.Bone;
            if (bone < 0 || bone >= skel.GetBoneCount()) continue;

            var attach = new BoneAttachment3D { Name = WingNodePrefix + part.Slot };
            skel.AddChild(attach);
            attach.BoneIdx = bone;

            var inst = scene.Instantiate<Node3D>();
            if (kurian) inst.Scale = new Vector3(WingKurianScale, WingKurianScale, WingKurianScale);
            attach.AddChild(inst);
            PrepareScene(scene, inst);
            if (enableShine && part.Slot == 0)
                ItemShine.Apply(inst, gear[InventoryConstants.VisBreast], 0);

            var anim = FindFirst<AnimationPlayer>(inst);
            if (anim != null)
                BindAnimations(anim, $"res://assets/wings/{part.Stem}{AnimMetaSuffix}", WingClipUse);
            anims[part.Slot] = anim;
        }
        if (enableShine) ItemShineLight.Refresh(body);
        return anims;
    }

    private static bool WingsShownIn(int[]? gear, int zone) =>
        gear != null && gear.Length > InventoryConstants.VisCosWing
        && System.Array.IndexOf(WingSuppressedZones, zone) < 0;

    private static string WingScenePath(WingPart part) => $"res://assets/wings/{part.Stem}.glb";

    private static void CollectWingPaths(List<string> into, int[]? gear, int zone)
    {
        if (!WingsShownIn(gear, zone)) return;
        _wingIndex ??= LoadWingIndex();
        for (int i = InventoryConstants.VisCosWing;
             i <= InventoryConstants.VisCosEmblem && i < gear!.Length; i++)
            if (gear[i] > 0 && _wingIndex.TryGetValue(gear[i], out var part))
                into.Add(WingScenePath(part));
    }

    private static Dictionary<int, WingPart> LoadWingIndex()
    {
        var map = new Dictionary<int, WingPart>();
        using var file = Godot.FileAccess.Open("res://assets/wings/index.json",
                                               Godot.FileAccess.ModeFlags.Read);
        if (file == null) return map;
        var parsed = Json.ParseString(file.GetAsText());
        if (parsed.VariantType != Variant.Type.Dictionary) return map;
        foreach (var kv in parsed.AsGodotDictionary())
        {
            string key = kv.Key.AsString();
            if (key == "_kurianBone")
            {
                _wingKurianBone = kv.Value.AsInt32();
                continue;
            }
            if (!int.TryParse(key, out int itemId)) continue;
            if (kv.Value.VariantType != Variant.Type.Dictionary) continue;
            var e = kv.Value.AsGodotDictionary();
            string stem = e.TryGetValue("model", out var mv) ? mv.AsString() : "";
            if (stem.Length == 0) continue;
            map[itemId] = new WingPart(
                stem,
                e.TryGetValue("bone", out var bv) ? bv.AsInt32() : WingDefaultBone,
                e.TryGetValue("slot", out var sv) ? sv.AsInt32() : 0);
        }
        return map;
    }

    private void WingTick(double now)
    {
        foreach (var e in _ents.Values)
        {
            if (e.WingAnims == null) continue;
            bool shown = e.Tier == AttachmentTier.Full && !e.AnimPaused;
            bool active = shown && e.Rate == AnimationRate.Full;
            if (active != e.WingsActive)
            {
                e.WingsActive = active;
                foreach (var anim in e.WingAnims)
                    if (anim != null) anim.Active = active;
            }
            if (!shown) continue;
            string state = EntityWingState(e, now);
            for (int s = 0; s < e.WingAnims.Length; s++)
                if (e.WingAnims[s] is { } anim)
                    PlayWingClip(anim, ref e.WingClips[s], state);
        }

        string selfState = SelfWingState(now);
        for (int s = 0; s < _selfWingAnims.Length; s++)
            if (_selfWingAnims[s] is { } anim)
                PlayWingClip(anim, ref _selfWingClips[s], selfState);
    }

    private static void AdvanceWings(Ent e, double step)
    {
        if (e.WingAnims == null || e.Tier != AttachmentTier.Full) return;
        foreach (var anim in e.WingAnims)
            anim?.Advance(step);
    }

    private static string EntityWingState(Ent e, double now)
    {
        if (e.Dead) return WingState.Die;
        if (e.ActionClip != null || now < e.ActionUntil) return WingState.Attack;
        return e.Clip is "run" or "walk" or "walk_reverse" ? WingState.Run : WingState.Breath;
    }

    private string SelfWingState(double now)
    {
        if (_selfDead) return WingState.Die;
        if (now < _selfActionUntil) return WingState.Attack;
        return _selfClip is "run" or "walk" or "walk_reverse" ? WingState.Run : WingState.Breath;
    }

    internal static void PlayWingClip(AnimationPlayer anim, ref string? clip, string state)
    {
        if (clip == state) return;
        int slot = state switch
        {
            WingState.Run => WingAnimSlot.Run,
            WingState.Attack => WingAnimSlot.Attack,
            WingState.Die => WingAnimSlot.Die,
            _ => WingAnimSlot.Breath,
        };
        string? name = AnimationNameAt(anim, slot) ?? AnimationNameAt(anim, WingAnimSlot.Breath);
        if (name == null || !anim.HasAnimation(name)) return;
        anim.SpeedScale = slot == WingAnimSlot.Run ? WingRunSpeedScale : 1f;
        PlayTracked(anim, name, AnimationMetaFor(anim, name)?.Blend ?? AnimBlend, loop: slot != WingAnimSlot.Die);
        clip = state;
    }
}
