using LibreKO.Common.Enums;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

internal static class MagicAreaTargets
{
    private const int CentreXSlot = 0;
    private const int CentreZSlot = 2;
    private const int NoCoordinate = 0;

    public static bool HasCentre(int[] data) =>
        (data.Length > CentreXSlot && data[CentreXSlot] != NoCoordinate)
        || (data.Length > CentreZSlot && data[CentreZSlot] != NoCoordinate);

    public static void Collect(
        SessionManager sessionManager,
        UserSession caster,
        byte moral,
        int radius,
        int[] data,
        List<UserSession> players,
        List<NpcInstance> npcs)
    {
        var centreX = Coordinate(data, CentreXSlot, caster.X);
        var centreZ = Coordinate(data, CentreZSlot, caster.Z);
        var radiusSq = (float)radius * radius;

        if (AffectsPlayer(caster, caster, moral)
            && Reach.DistanceSquared(caster.X, caster.Z, centreX, centreZ) <= radiusSq)
            players.Add(caster);

        foreach (var player in sessionManager.Regions.GetNearbyUsers(caster))
        {
            if (AffectsPlayer(caster, player, moral)
                && Reach.DistanceSquared(player.X, player.Z, centreX, centreZ) <= radiusSq)
                players.Add(player);
        }

        if (!AffectsNpcs(moral))
            return;

        foreach (var npc in sessionManager.Regions.GetNearbyNpcs(caster))
        {
            if (npc.IsAlive && npc.ZoneId == caster.ZoneId && NpcHostility.IsAttackableBy(npc, caster)
                && Reach.DistanceSquared(npc.X, npc.Z, centreX, centreZ) <= radiusSq)
                npcs.Add(npc);
        }
    }

    private static bool AffectsPlayer(UserSession caster, UserSession target, byte moral)
    {
        if (target.Hp <= 0)
            return false;

        if (target.CharacterId == caster.CharacterId)
            return (SkillMoral)moral is SkillMoral.Self or SkillMoral.FriendWithMe or SkillMoral.FriendExceptMe
                or SkillMoral.Party or SkillMoral.PartyAll or SkillMoral.AreaFriend or SkillMoral.AreaAll;

        var isAlly = target.Nation == caster.Nation;
        var isFoe = PvpRules.IsEnemy(caster, target);
        return (SkillMoral)moral switch
        {
            SkillMoral.AreaEnemy or SkillMoral.SelfArea => isFoe,
            SkillMoral.AreaFriend => isAlly,
            SkillMoral.AreaAll => true,
            SkillMoral.Npc or SkillMoral.Enemy or SkillMoral.All or SkillMoral.None => isFoe,
            SkillMoral.Self or SkillMoral.FriendWithMe or SkillMoral.FriendExceptMe
                or SkillMoral.Party or SkillMoral.PartyAll => isAlly,
            _ => isFoe
        };
    }

    private static bool AffectsNpcs(byte moral) =>
        (SkillMoral)moral is SkillMoral.AreaEnemy or SkillMoral.AreaAll or SkillMoral.SelfArea
            or SkillMoral.Npc or SkillMoral.Enemy or SkillMoral.All or SkillMoral.None;

    private static float Coordinate(int[] data, int slot, float fallback) =>
        data.Length > slot && data[slot] != NoCoordinate ? data[slot] : fallback;
}
