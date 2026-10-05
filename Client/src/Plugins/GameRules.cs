using LibreKO.Domain;

namespace LibreKO.Plugins;

internal static class GameRules
{
    public static GameHpState HpState(IEnumerable<(int Type1, int BuffType, int TimeDamage)> effects)
    {
        bool poisoned = false, lasting = false;
        foreach (var (type1, buffType, timeDamage) in effects)
        {
            if (buffType == BuffKind.Undead) return GameHpState.Undead;
            if (type1 != MagicType.DotHeal) continue;
            poisoned |= timeDamage < 0;
            lasting |= timeDamage > 0;
        }
        return poisoned ? GameHpState.Poisoned : lasting ? GameHpState.Lasting : GameHpState.Normal;
    }

    public static int WrapStep(int delta, int count) => count <= 0 ? 0 : (delta % count + count) % count;

    public static short TooltipCount(int count) => (short)Math.Clamp(count, 1, short.MaxValue);

    public static short TooltipDurability(int durability) => (short)Math.Clamp(durability, 0, short.MaxValue);

    public static GameEntityKind EntityKind(bool isNpc, bool attackable, int npcType) =>
        !isNpc ? GameEntityKind.Player
        : !attackable ? GameEntityKind.Npc
        : npcType == NpcTypes.Boss ? GameEntityKind.Boss
        : GameEntityKind.Monster;
}

internal sealed class MapChangeTracker
{
    private bool _seen;
    private int _zone;
    private float _x, _z, _heading;
    private readonly List<MiniMap.Blip> _blips = new();

    public bool PositionChanged(int zone, float x, float z, float heading)
    {
        if (_seen && zone == _zone && x == _x && z == _z && heading == _heading) return false;
        _seen = true;
        _zone = zone;
        _x = x;
        _z = z;
        _heading = heading;
        return true;
    }

    public bool BlipsChanged(IReadOnlyList<MiniMap.Blip> blips)
    {
        if (blips.Count == _blips.Count)
        {
            int i = 0;
            while (i < blips.Count && blips[i] == _blips[i]) i++;
            if (i == blips.Count) return false;
        }
        _blips.Clear();
        for (int i = 0; i < blips.Count; i++) _blips.Add(blips[i]);
        return true;
    }
}

internal readonly record struct ClanCape(int CapeId, int R, int G, int B);

internal sealed class ClanCapeBook
{
    private readonly Dictionary<int, ClanCape> _capes = new();

    public void Record(int clanId, ClanCape cape)
    {
        if (clanId > 0) _capes[clanId] = cape;
    }

    public ClanCape? Find(int clanId) => _capes.TryGetValue(clanId, out var cape) ? cape : null;
}
