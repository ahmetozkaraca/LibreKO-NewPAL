using Godot;

namespace LibreKO;

public partial class World
{
    private const float MinHeadHeight = 0.4f;
    private const float DefaultFootprint = 0.9f, DefaultBound = 1.0f;
    private const float FootprintMin = 0.45f, FootprintMax = 6f;
    private const float BoundMin = 0.7f, BoundMax = 10f;
    private const float HalfExtent = 0.5f;
    private const int StrongMobLevelGap = 4;

    private static readonly Color FriendlyNpcName = new(0.55f, 0.85f, 1f);
    private static readonly Color StrongMobName = new(1f, 0.35f, 0.30f);
    private static readonly Color EvenMobName = new(1f, 0.85f, 0.35f);
    private static readonly Color WeakMobName = new(0.5f, 1f, 0.5f);

    private PlateStack? _selfPlate;
    private Label3D? _selfNameTag;
    private bool _selfNameTagFound;

    private void ApplyEntityTitle(Ent ent, int titleId)
    {
        ent.Plate?.SetTitle(TitleTextOf(titleId));
    }

    private static string TitleTextOf(int titleId) =>
        titleId != 0 && AchievementData.TitleOf(titleId) is { } title ? title.Name : "";

    private void OnEntityTitle(int charId, int titleId)
    {
        if (charId == _myId)
        {
            SelfPlate()?.SetTitle(TitleTextOf(titleId));
            RefreshTitleButton();
            if (_titleShown) RebuildTitleList();
            return;
        }

        if (_ents.TryGetValue(charId, out var ent))
            ApplyEntityTitle(ent, titleId);
    }

    private PlateStack? SelfPlate()
    {
        if (_selfPlate != null) return _selfPlate;
        if (_self == null) return null;

        if (!_selfNameTagFound)
        {
            _selfNameTagFound = true;
            _selfNameTag = _self.FindFirst<Label3D>();
        }

        if (_selfNameTag == null || !GodotObject.IsInstanceValid(_selfNameTag)) return null;
        return _selfPlate = new PlateStack(_selfNameTag);
    }

    private void ApplySelfClan(string clanName) => SelfPlate()?.SetClan(clanName);

    private float HeadHeightOf(int charId)
    {
        bool sitting = charId == _myId
            ? _selfSitting || _stalls.ContainsKey(charId)
            : _ents.TryGetValue(charId, out var sitEnt) && (sitEnt.Sitting || _stalls.ContainsKey(charId));

        if (charId != _myId)
        {
            float height = _ents.TryGetValue(charId, out var e) && e.NameTag is { } tag
                ? Mathf.Max(MinHeadHeight, tag.Position.Y)
                : StandingNameTagHeight;
            return sitting ? Mathf.Min(height, SittingNameTagHeight) : height;
        }
        if (!_selfNameTagFound)
        {
            _selfNameTagFound = true;
            _selfNameTag = _self?.FindFirst<Label3D>();
        }
        float selfHeight = Mathf.Max(MinHeadHeight, _selfNameTag?.Position.Y ?? StandingSelfNameTagHeight);
        return sitting ? Mathf.Min(selfHeight, SittingNameTagHeight) : selfHeight;
    }

    private static Aabb? BodyBounds(Node3D body)
    {
        Aabb? merged = null;

        void Walk(Node n)
        {
            if (n is Cape or BoneAttachment3D) return;
            if (n is MeshInstance3D { Mesh: not null } mi)
            {
                var a = mi.GlobalTransform * mi.GetAabb();
                if (a.Size != Vector3.Zero)
                    merged = merged.HasValue ? merged.Value.Merge(a) : a;
            }
            foreach (var child in n.Kids()) Walk(child);
        }

        Walk(body);
        return merged;
    }

    private static (float Footprint, float Bound) RadiiOf(Aabb? bounds)
    {
        if (bounds is not { } box) return (DefaultFootprint, DefaultBound);
        var s = box.Size;
        return (Mathf.Clamp(Mathf.Max(s.X, s.Z) * HalfExtent, FootprintMin, FootprintMax),
                Mathf.Clamp(s.Length() * HalfExtent, BoundMin, BoundMax));
    }

    private Color PlayerNameColor(int nation) =>
        nation == Net.I.Nation ? NamePlate.Ally : NamePlate.Enemy;

    private Color NameColor(EntitySnapshot info)
    {
        if (!info.IsNpc) return PlayerNameColor(info.Nation);
        if (!info.Attackable) return FriendlyNpcName;
        int d = info.Level - Sheet.Level;
        if (d >= StrongMobLevelGap) return StrongMobName;
        if (d >= 0) return EvenMobName;
        return WeakMobName;
    }
}
