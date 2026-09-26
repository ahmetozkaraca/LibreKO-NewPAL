using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

public interface ITownNpcService
{
    Task<bool> TryServeAsync(UserSession session, NpcData npcData);
}

public class TownNpcService(
    ICombatNotificationService combatNotifications,
    IDailyQuestPacketCoordinator dailyQuests) : ITownNpcService
{
    public async Task<bool> TryServeAsync(UserSession session, NpcData npcData)
    {
        if (!npcData.IsNpc)
            return false;

        switch (npcData.NpcType)
        {
            case NpcData.TypeHealer:
                await RestoreAsync(session);
                return true;
            case NpcData.TypeQuestBoard:
                await dailyQuests.SendListAsync(session);
                return true;
            default:
                return false;
        }
    }

    private async Task RestoreAsync(UserSession session)
    {
        session.Heal(session.MaxHp);
        session.WithLock(s => s.Mp = s.MaxMp);
        await combatNotifications.SendHpChangeAsync(session);
        await combatNotifications.SendMspChangeAsync(session);
    }
}
