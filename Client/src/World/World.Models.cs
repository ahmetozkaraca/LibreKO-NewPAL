using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World
{
    private const string FxPlugRoot = "res://assets/npcs/";
    private const string FxPlugExtension = ".fxplug.json";

    private static readonly Dictionary<string, FxPlugDef[]> FxPlugCache = new();

    internal static void AttachCharacterFxPlugs(Node3D body, string modelStem)
    {
        if (string.IsNullOrEmpty(modelStem)) return;
        AttachFxPlugs(body, FxPlugRoot + modelStem + FxPlugExtension);
    }

    internal static void AttachFxPlugs(Node3D body, string path)
    {
        var plugs = FxPlugsAt(path);
        if (plugs.Length == 0) return;

        var skeleton = body.FindFirst<Skeleton3D>();
        int bones = skeleton?.GetBoneCount() ?? 0;
        foreach (var plug in plugs)
        {
            bool onBone = skeleton != null && plug.Bone >= 0 && plug.Bone < bones;
            Node3D parent = onBone ? skeleton! : body;
            if (Fx.Spawn(plug.Fx, parent, plug.Pos, oneShot: false, sizeScale: plug.Scale) is not FxInstance fx) continue;
            fx.DetailOnly = onBone;
            if (onBone) fx.PinBone(skeleton!, plug.Bone, null, plug.Pos, plug.Dir, inheritScale: false);
            else fx.Pin(body, body, plug.Pos, plug.Dir, inheritScale: false);
        }
    }

    private static FxPlugDef[] FxPlugsAt(string path)
    {
        if (FxPlugCache.TryGetValue(path, out var cached)) return cached;
        using var file = Godot.FileAccess.FileExists(path) ? Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read) : null;
        var plugs = file == null ? System.Array.Empty<FxPlugDef>() : FxDefinitionParser.ParsePlugs(file.GetAsText());
        FxPlugCache[path] = plugs;
        return plugs;
    }

    private static float ModelTopY(Node node)
    {
        float top = 0f;
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            var a = mi.Mesh.GetAabb();
            top = a.Position.Y + a.Size.Y;
        }
        foreach (var c in node.Kids())
            top = Mathf.Max(top, ModelTopY(c));
        return top;
    }

    private const int SceneLoadsInFlightMax = 6;
    private const string MobIndexPath = "res://assets/npcs/index.json";
    private const string PlayerIndexPath = "res://assets/characters/index.json";

    private readonly Dictionary<string, PackedScene?> _scenes = new();
    private readonly HashSet<string> _scenesInFlight = new();
    private readonly List<string> _scenesLanded = new();
    private readonly List<string> _lookPaths = new();
    private Func<string, PackedScene?>? _sceneAt;
    private Dictionary<int, string>? _mobIndex;
    private Dictionary<int, string>? _playerIndex;

    private Func<string, PackedScene?> SceneAt => _sceneAt ??= SceneNow;

    private sealed class AnimMeta
    {
        public string Name = "";
        public float Start, End, Fps = 30f, Blend, Strike0, Strike1, TraceStart, TraceEnd;
        public float Sound0, Sound1;

        public float SoundTime(int slot) => EventTime(slot == 0 ? Sound0 : Sound1);

        public float StrikeTime(int slot) => EventTime(slot == 0 ? Strike0 : Strike1);

        public float TraceStartTime => EventTime(TraceStart);

        public float TraceEndTime => EventTime(TraceEnd);

        private float EventTime(float frame) =>
            frame < Start || frame > End || Fps <= 0f ? -1f : (frame - Start) / Fps;
    }

    private static PackedScene? LoadScene(string path) =>
        ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as PackedScene : null;

    private PackedScene? SceneNow(string path)
    {
        if (_scenes.TryGetValue(path, out var cached)) return cached;
        var scene = _scenesInFlight.Remove(path)
            ? ResourceLoader.LoadThreadedGet(path) as PackedScene
            : LoadScene(path);
        _scenes[path] = scene;
        return scene;
    }

    private void PollSceneLoads()
    {
        if (_scenesInFlight.Count == 0) return;
        _scenesLanded.Clear();
        foreach (string path in _scenesInFlight)
        {
            var status = ResourceLoader.LoadThreadedGetStatus(path);
            if (status == ResourceLoader.ThreadLoadStatus.InProgress) continue;
            _scenesLanded.Add(path);
            _scenes[path] = status == ResourceLoader.ThreadLoadStatus.InvalidResource
                ? LoadScene(path)
                : ResourceLoader.LoadThreadedGet(path) as PackedScene;
        }
        foreach (string path in _scenesLanded) _scenesInFlight.Remove(path);
    }

    private bool SceneReady(string path)
    {
        if (_scenes.ContainsKey(path)) return true;
        if (_scenesInFlight.Contains(path) || _scenesInFlight.Count >= SceneLoadsInFlightMax) return false;
        if (!ResourceLoader.Exists(path)) { _scenes[path] = null; return true; }
        if (ResourceLoader.LoadThreadedRequest(path) != Error.Ok)
        {
            _scenes[path] = LoadScene(path);
            return true;
        }
        _scenesInFlight.Add(path);
        return false;
    }

    private bool ScenesReady(IReadOnlyList<string> paths)
    {
        bool ready = true;
        foreach (string path in paths)
            ready &= SceneReady(path);
        return ready;
    }

    private string[] SpawnPaths(EntitySnapshot info)
    {
        if (info.ObjectType == NpcTypes.ObjectType.MapObject) return System.Array.Empty<string>();
        _lookPaths.Clear();
        bool npcLook = info.IsNpc && !IsStatue(info);
        if (BodyScenePath(npcLook, npcLook ? info.ModelId : info.Race) is { } body) _lookPaths.Add(body);
        CollectLookPaths(_lookPaths, npcLook, info.Race, info.Face, info.Hair, info.Gear, info.HelmetHidden,
                         info.NpcType, info.NpcId, info.ClanGrade);
        return _lookPaths.ToArray();
    }

    private string? BodyScenePath(bool npc, int key)
    {
        var index = npc
            ? _mobIndex ??= LoadIdIndex(MobIndexPath)
            : _playerIndex ??= LoadIdIndex(PlayerIndexPath);
        if (!index.TryGetValue(key, out var stem)) return null;
        return npc ? $"res://assets/npcs/{stem}.glb" : $"res://assets/characters/{stem}.glb";
    }

    private PackedScene? ResolveMobScene(int modelId) =>
        BodyScenePath(npc: true, modelId) is { } path ? SceneNow(path) : null;

    private PackedScene? ResolvePlayerScene(int race) =>
        BodyScenePath(npc: false, race) is { } path ? SceneNow(path) : null;

    private sealed class PartsIndex
    {
        public System.Collections.Generic.Dictionary<int, int> Items = new();
        public System.Collections.Generic.Dictionary<int, (string Face, string Hair)> Races = new();
    }
    private PartsIndex? _partsIndex;
    private bool _partsLoaded;
    private static readonly (int Gear, int Part)[] ArmorSlotToPart =
        { (0, 0), (1, 1), (3, 2), (4, 3), (2, 5) };

    private readonly System.Collections.Generic.Dictionary<string, (Mesh? Mesh, Skin? Skin)> _partCache = new();

    private sealed class WeaponInfo
    {
        public string Stem = "";
        public int Joint;
        public Vector3 Pos;
        public Quaternion Quat = Quaternion.Identity;
        public Vector3 Scale = Vector3.One;
        public Vector3? FxPos;
        public string FxGuide = "";
        public int TraceSteps;
        public uint TraceColor = 0xFFFFFFFF;
        public float Trace0, Trace1;
    }
    private System.Collections.Generic.Dictionary<int, WeaponInfo>? _weaponIndex;

    private System.Collections.Generic.Dictionary<int, int>? _weaponCat;
    private System.Collections.Generic.Dictionary<int, System.Collections.Generic.Dictionary<int, string>>? _glowCats;
    private System.Collections.Generic.Dictionary<int, System.Collections.Generic.Dictionary<int, string>>? _glowTails;
    private bool _glowLoaded;

    private static readonly System.Collections.Generic.HashSet<int> NoWeaponNpcIds = new()
    {
        8002, 8003,
        13013,
    };

    private bool TryResolveWeaponGlow(int itemId, out int baseItemId, out string fxName, out string tailFx)
    {
        tailFx = "";
        baseItemId = ResolveWeaponBaseId(itemId);
        if (TryGlowFor(baseItemId, out fxName))
        {
            tailFx = TailFor(baseItemId);
            return true;
        }

        int bestBase = 0, bestExt = int.MaxValue;
        string? bestFx = null;
        if (_weaponCat != null)
        {
            foreach (var candidate in _weaponCat.Keys)
            {
                int ext = itemId - candidate;
                if (ext < 0 || ext > 9999 || ext >= bestExt) continue;
                if (!TryGlowFor(candidate, out var candidateFx)) continue;
                bestBase = candidate;
                bestExt = ext;
                bestFx = candidateFx;
            }
        }
        if (bestFx == null) return false;
        baseItemId = bestBase;
        fxName = bestFx;
        tailFx = TailFor(bestBase);
        return true;

        string TailFor(int candidateBase)
        {
            int ext = itemId - candidateBase;
            if (_weaponCat != null && _glowTails != null
                && _weaponCat.TryGetValue(candidateBase, out int cat)
                && _glowTails.TryGetValue(cat, out var exts)
                && exts.TryGetValue(ext, out var tail))
                return tail;
            return "";
        }

        bool TryGlowFor(int candidateBase, out string resolvedFx)
        {
            resolvedFx = "";
            if (_weaponCat == null || _glowCats == null) return false;
            int ext = itemId - candidateBase;
            if (ext < 0 || ext > 9999) return false;
            if (_weaponCat.TryGetValue(candidateBase, out int cat)
                && _glowCats.TryGetValue(cat, out var exts)
                && exts.TryGetValue(ext, out var fx))
            {
                resolvedFx = fx;
                return true;
            }
            return false;
        }
    }

    private static readonly string[] IdleClips = { "basic", "breath", "base", "stand", "wait" };
    private static readonly string[] WalkClips = { "walk", "move", "run" };
    private static readonly string[] RunClips = { "run", "walk", "move" };
    private static readonly string[] WalkReverseClips = { "walk_reverse", "walk_back", "backward", "walk", "move" };
    private static readonly string[] SitClips = { "SitDown_Breath", "sit", "sitting", "seat", "rest" };
    private static readonly string[] SitDownClips = { "SitDown", "sit_down", "sit" };
    private static readonly string[] StandUpClips = { "StandUp", "0StandUp", "stand_up", "stand" };

    private static readonly string[] SwordIdleClips = { "breath_sword0", "breath_sword1", "breath" };
    private static readonly string[] DaggerIdleClips = { "breath_Dagger", "breath_Dagger1", "breath" };
    private static readonly string[] DualIdleClips = { "breath_dual0", "breath_dual1", "breath" };
    private static readonly string[] TwoHandIdleClips = { "breath_TwoHand0", "breath_TwoHand1", "breath" };
    private static readonly string[] BluntIdleClips = { "breath_blunt0", "breath_blunt1", "breath" };
    private static readonly string[] TwoBluntIdleClips = { "breath_Twoblunt0", "breath_Twoblunt1", "breath" };
    private static readonly string[] AxeIdleClips = { "breath_Axe0", "breath_Axe1", "breath" };
    private static readonly string[] SpearIdleClips = { "breath_Spear0", "breath" };
    private static readonly string[] PolearmIdleClips = { "breath_Polearm0", "breath" };
    private static readonly string[] BowIdleClips = { "breath_Bow0", "breath" };
    private static readonly string[] CrossbowIdleClips =
        { "breath_CrossBow0", "breath_CorossBow0", "breath_Bow0", "breath" };
    private static readonly string[] StaffIdleClips = { "breath_Bash0", "breath" };
    private static readonly string[] JamadarIdleClips = { "breathe_jamadar", "breath_Kick0", "breath" };
    private static readonly string[] UnarmedIdleClips = { "breath_Kick0", "breath", "basic" };

    private static T? FindFirst<T>(Node n) where T : class => n.FindFirst<T>();

    internal static System.Collections.Generic.Dictionary<int, MeshInstance3D> BodyParts(Node body)
    {
        var parts = new System.Collections.Generic.Dictionary<int, MeshInstance3D>();
        void Walk(Node x)
        {
            foreach (var c in x.Kids())
            {
                if (c is BoneAttachment3D || c.Name == TransformNodeName) continue;
                if (c is MeshInstance3D mi && PartNodeIndex(mi.Name) is var idx && idx >= 0)
                    parts[idx] = mi;
                Walk(c);
            }
        }
        Walk(body);
        return parts;
    }

    internal static AnimationPlayer? BodyAnim(Node body)
    {
        foreach (var c in body.Kids())
        {
            if (c is BoneAttachment3D || c.Name == TransformNodeName) continue;
            if (c is AnimationPlayer ap) return ap;
            if (BodyAnim(c) is { } nested) return nested;
        }
        return null;
    }

    private static List<T> FindAll<T>(Node n) where T : class => n.FindAll<T>();

    internal static string SafeModelName(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length);
        foreach (char ch in name.ToLowerInvariant())
            sb.Append((char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' || ch == '.') ? ch : '_');
        return sb.ToString();
    }

    private const float PlaceholderLabelHeight = 2.2f;
    private static readonly Color HostileCapsule = new(0.8f, 0.3f, 0.25f);
    private static readonly Color FriendlyCapsule = new(0.4f, 0.85f, 0.4f);
    private static readonly Color KarusCapsule = new(0.85f, 0.4f, 0.4f);
    private static readonly Color ElmoradCapsule = new(0.45f, 0.6f, 1f);

    private static Color ColorFor(EntitySnapshot info)
    {
        if (info.IsNpc) return info.Attackable ? HostileCapsule : FriendlyCapsule;
        return info.Nation == Nations.Karus ? KarusCapsule : ElmoradCapsule;
    }

    private static Node3D MakeMapObjectEntity(string name)
    {
        var body = new Node3D();
        body.AddChild(NameLabel(name, PlaceholderLabelHeight));
        return body;
    }

    private static MeshInstance3D MakeEntity(Color color, string name)
    {
        var body = new MeshInstance3D { Mesh = new CapsuleMesh() };
        body.MaterialOverride = new StandardMaterial3D { AlbedoColor = color };
        body.AddChild(NameLabel(name, PlaceholderLabelHeight));
        return body;
    }
}

