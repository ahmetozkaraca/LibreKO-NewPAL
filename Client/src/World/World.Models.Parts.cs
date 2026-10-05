using System;
using System.Collections.Generic;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private const string CharacterPartDir = "characters";
    private const string ArmorPartDir = "items/armor";
    private const int FacePart = 4;
    private const int HairPart = 5;
    private const int BodyPartSlots = 6;

    private static readonly int HelmetGearIndex =
        System.Array.IndexOf(InventoryConstants.VisualSlots, InventoryConstants.Head);

    private void GraftEquipment(Node3D body, int race, int face, int[]? gear, int hair,
                               bool hideHelmet = false, Dictionary<int, MeshInstance3D>? known = null)
    {
        if (!_partsLoaded) { _partsIndex = LoadPartsIndex(); _partsLoaded = true; }
        if (_partsIndex == null) return;

        var parts = known ?? BodyParts(body);
        foreach (var part in parts.Values)
        {
            ItemShine.Clear(part);
            part.MaterialOverlay = null;
            part.MaterialOverride = null;
        }

        if (FacePartStem(race, face) is { } faceStem) GraftPart(parts, FacePart, faceStem, CharacterPartDir);

        var costume = gear != null
            ? CostumeLook.Dress(gear, hideHelmet, ArmorResource,
                (part, resource, itemId) => GraftArmor(parts, part, itemId, resource, race))
            : null;
        bool helmet = costume?.Contains(CostumeLook.HeadPart) == true
                      || !hideHelmet && gear != null
                      && gear.Length > HelmetGearIndex && gear[HelmetGearIndex] > 0;
        if (!helmet && HairPartStem(race, HairCode.StyleOf(hair)) is { } hairStem
            && GraftPart(parts, HairPart, hairStem, CharacterPartDir)
            && HairCode.TintOf(hair) is { } tint)
            CharacterPreview.TintHair(parts[HairPart], tint);

        if (gear != null)
            foreach (var (gi, pn) in ArmorSlotToPart)
            {
                if (gi >= gear.Length || gear[gi] <= 0) continue;
                if (hideHelmet && gi == HelmetGearIndex) continue;
                if (costume?.Contains(pn) == true) continue;
                int resource = ArmorResource(gear[gi]);
                if (resource != 0 && GraftArmor(parts, pn, gear[gi], resource, race))
                    ItemShine.Apply(parts[pn], gear[gi], pn);
            }
        Cape.RefreshBody(body);
    }

    private bool GraftPart(Dictionary<int, MeshInstance3D> parts, int partNode, string stem, string dir)
    {
        if (!parts.TryGetValue(partNode, out var target)) return false;
        if (PartMesh(PartPath(dir, stem)) is not { } part) return false;
        target.Mesh = part.Mesh;
        target.Skin = part.Skin;
        SkinShare.FixBounds(target);
        target.Visible = true;
        target.MaterialOverlay = null;
        return true;
    }

    private static string PartPath(string dir, string stem) => $"res://assets/{dir}/{stem}.glb";

    private void CollectLookPaths(List<string> into, bool npc, int race, int face, int hair, int[]? gear,
                                  bool hideHelmet, int npcType, int npcId, int clanGrade)
    {
        CollectWeaponPaths(into, gear, npcType, npcId);
        if (npc) return;

        if (!_partsLoaded) { _partsIndex = LoadPartsIndex(); _partsLoaded = true; }
        if (_partsIndex != null)
        {
            AddPartPath(into, FacePartStem(race, face), CharacterPartDir);
            var costume = gear != null
                ? CostumeLook.Dress(gear, hideHelmet, ArmorResource,
                    (_, resource, itemId) => AddArmorPaths(into, itemId, resource, race))
                : null;
            bool helmet = costume?.Contains(CostumeLook.HeadPart) == true
                          || !hideHelmet && gear != null
                          && gear.Length > HelmetGearIndex && gear[HelmetGearIndex] > 0;
            if (!helmet) AddPartPath(into, HairPartStem(race, HairCode.StyleOf(hair)), CharacterPartDir);
            if (gear != null)
                foreach (var (gi, _) in ArmorSlotToPart)
                {
                    if (gi >= gear.Length || gear[gi] <= 0 || (hideHelmet && gi == HelmetGearIndex)) continue;
                    AddArmorPaths(into, gear[gi], ArmorResource(gear[gi]), race);
                }
        }
        CollectWingPaths(into, gear, _zone);
        if (ClanGauntletPath(race, clanGrade, out _) is { } gauntlet) into.Add(gauntlet);
    }

    private void AddPartPath(List<string> into, string? stem, string dir)
    {
        if (stem == null) return;
        string path = PartPath(dir, stem);
        if (!_partCache.ContainsKey(path)) into.Add(path);
    }

    private bool AddArmorPaths(List<string> into, int itemId, int resource, int race)
    {
        if (resource == 0) return false;
        bool any = false;
        foreach (string stem in ArmorStems(itemId, resource, race))
        {
            string path = PartPath(ArmorPartDir, stem);
            if (_scenes.TryGetValue(path, out var known) ? known == null : !ResourceLoader.Exists(path)) continue;
            any = true;
            if (!_partCache.ContainsKey(path)) into.Add(path);
        }
        return any;
    }

    private const string PartNodeMarker = "_part";
    private const int NoPart = -1;

    private static int PartNodeIndex(string nodeName)
    {
        int i = nodeName.LastIndexOf(PartNodeMarker, StringComparison.Ordinal);
        if (i < 0) return NoPart;
        return int.TryParse(nodeName.AsSpan(i + PartNodeMarker.Length), out int n) ? n : NoPart;
    }

    private int ArmorResource(int itemId) =>
        _partsIndex != null
        && (_partsIndex.Items.TryGetValue(itemId, out int r) || _partsIndex.Items.TryGetValue(ItemData.BaseId(itemId), out r))
            ? r : 0;

    private bool GraftArmor(Dictionary<int, MeshInstance3D> parts, int partNode, int itemId, int resource, int race)
    {
        foreach (string stem in ArmorStems(itemId, resource, race))
            if (GraftPart(parts, partNode, stem, ArmorPartDir)) return true;
        return false;
    }

    private (Mesh Mesh, Skin? Skin)? ArmorMesh(int itemId, int resource, int race)
    {
        if (resource == 0) return null;
        foreach (string stem in ArmorStems(itemId, resource, race))
            if (PartMesh(PartPath(ArmorPartDir, stem)) is { } mesh) return mesh;
        return null;
    }

    private static string[] ArmorStems(int itemId, int resource, int race) =>
        CostumeLook.PartStems(CostumeLook.PartPrefix(itemId, ItemData.Get(itemId)?.SaleType ?? 0), resource, race);

    private string? FacePartStem(int race, int face)
    {
        if (_partsIndex == null || !_partsIndex.Races.TryGetValue(race, out var rr) || rr.Face.Length == 0)
            return null;
        return $"{rr.Face}{face:D2}";
    }

    private string? HairPartStem(int race, int hair)
    {
        if (_partsIndex == null || !_partsIndex.Races.TryGetValue(race, out var rr) || rr.Hair.Length == 0)
            return null;
        return CharacterPreview.HairStem(rr.Hair, hair);
    }

    private static PartsIndex LoadPartsIndex()
    {
        var idx = new PartsIndex();
        using (var f = Godot.FileAccess.Open("res://assets/items/armor/index.json", Godot.FileAccess.ModeFlags.Read))
            if (f != null && Json.ParseString(f.GetAsText()).AsGodotDictionary() is { } root
                && root.TryGetValue("items", out var itemsV) && itemsV.AsGodotDictionary() is { } items)
                foreach (var k in items.Keys)
                    if (int.TryParse(k.AsString(), out int id)) idx.Items[id] = items[k].AsInt32();
        using (var f = Godot.FileAccess.Open("res://assets/characters/faces.json", Godot.FileAccess.ModeFlags.Read))
            if (f != null && Json.ParseString(f.GetAsText()).AsGodotDictionary() is { } root
                && root.TryGetValue("races", out var racesV) && racesV.AsGodotDictionary() is { } races)
                foreach (var k in races.Keys)
                    if (int.TryParse(k.AsString(), out int rid) && races[k].AsGodotDictionary() is { } e)
                        idx.Races[rid] = (e.TryGetValue("facePart", out var fp) ? fp.AsString() : "",
                                          e.TryGetValue("hairPart", out var hp) ? hp.AsString() : "");
        return idx;
    }

    private static System.Collections.Generic.Dictionary<int, string> LoadIdIndex(string path)
    {
        var map = new System.Collections.Generic.Dictionary<int, string>();
        using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (f == null) return map;
        var parsed = Json.ParseString(f.GetAsText());
        if (parsed.VariantType == Variant.Type.Dictionary)
        {
            var d = parsed.AsGodotDictionary();
            foreach (var k in d.Keys)
                if (int.TryParse(k.AsString(), out int id))
                    map[id] = d[k].AsString();
        }
        return map;
    }
}
