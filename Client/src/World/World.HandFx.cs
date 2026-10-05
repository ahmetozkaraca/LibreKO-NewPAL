using System.Collections.Generic;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private const string HandFxIndexPath = "res://assets/handfx/index.json";
    private const int Hands = 2;

    private static readonly int[] HandFxSuppressedZones = { 29, 45, 57, 58, 59, 60, 85, 89 };

    private static class HandFxVariant
    {
        public const int Right = 0;
        public const int Left = 1;
        public const int RightKurian = 2;
        public const int LeftKurian = 3;
    }

    private static readonly string[] HandFxVariantKeys = { "r", "l", "rk", "lk" };

    private static Dictionary<int, FxPlugDef[][]>? _handFxIndex;

    internal static void AttachHandFx(Node3D body, int[]? gear, int race, int zone)
    {
        var skel = body.FindFirst<Skeleton3D>();
        if (skel == null) return;
        var worn = new Dictionary<string, FxInstance>();
        foreach (var child in skel.Kids())
            if (child is FxInstance { Group: FxGroup.HandFx, Holder: string look } fx) worn[look] = fx;

        AddHandFx(skel, gear, race, zone, worn);
        foreach (var fx in worn.Values) Fx.Recycle(fx);
    }

    private static void AddHandFx(Skeleton3D skel, int[]? gear, int race, int zone, Dictionary<string, FxInstance> worn)
    {
        if (gear == null || gear.Length <= InventoryConstants.VisCosGloveLeft) return;
        if (System.Array.IndexOf(HandFxSuppressedZones, zone) >= 0) return;

        _handFxIndex ??= LoadHandFxIndex();
        if (_handFxIndex.Count == 0) return;
        bool kurian = IsKurianRace(race);
        int bones = skel.GetBoneCount();

        for (int hand = 0; hand < Hands; hand++)
        {
            int itemId = gear[hand == 0
                ? InventoryConstants.VisCosGloveRight
                : InventoryConstants.VisCosGloveLeft];
            if (itemId <= 0 || !_handFxIndex.TryGetValue(itemId, out var variants)) continue;
            int variant = hand == 0
                ? (kurian ? HandFxVariant.RightKurian : HandFxVariant.Right)
                : (kurian ? HandFxVariant.LeftKurian : HandFxVariant.Left);

            var parts = variants[variant];
            for (int index = 0; index < parts.Length; index++)
            {
                var part = parts[index];
                if (part.Bone < 0 || part.Bone >= bones) continue;
                string look = $"{hand}/{itemId}/{variant}/{index}";
                if (worn.Remove(look)) continue;
                if (Fx.Spawn(part.Fx, skel, Vector3.Zero, oneShot: false, sizeScale: part.Scale) is not FxInstance fx) continue;
                fx.Group = FxGroup.HandFx;
                fx.DetailOnly = true;
                fx.Holder = look;
                fx.PinBoneFixed(skel, part.Bone, part.Pos);
            }
        }
    }

    private static Dictionary<int, FxPlugDef[][]> LoadHandFxIndex()
    {
        using var file = Godot.FileAccess.Open(HandFxIndexPath, Godot.FileAccess.ModeFlags.Read);
        return file == null ? new Dictionary<int, FxPlugDef[][]>()
            : FxDefinitionParser.ParsePlugSets(file.GetAsText(), HandFxVariantKeys);
    }
}
