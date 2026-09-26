using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

public interface IMagicCombatEffectService
{
    Task<bool> ExecuteAsync(
        UserSession caster, MagicData magic, MagicSkillType skillType, int skillId, int targetId,
        int[] data, MagicCharge charge);
    Task CancelAsync(UserSession target, int skillId);
}

public class MagicCombatEffectService(
    MagicMeleeService meleeService,
    MagicRangedService rangedService,
    MagicOverTimeService overTimeService,
    MagicAreaService areaService) : IMagicCombatEffectService
{
    public async Task<bool> ExecuteAsync(
        UserSession caster, MagicData magic, MagicSkillType skillType, int skillId, int targetId,
        int[] data, MagicCharge charge)
    {
        switch (skillType)
        {
            case MagicSkillType.Melee:
                return await meleeService.ExecuteAsync(caster, magic, skillId, targetId, data, charge);
            case MagicSkillType.Ranged:
                return await rangedService.ExecuteAsync(caster, magic, skillId, targetId, data, charge);
            case MagicSkillType.OverTime:
                await overTimeService.ExecuteAsync(caster, magic, skillId, targetId, data, charge);
                return true;
            case MagicSkillType.Area:
                await areaService.ExecuteAsync(caster, magic, skillId, targetId, data, charge);
                return true;
            default:
                return false;
        }
    }

    public Task CancelAsync(UserSession target, int skillId)
    {
        target.ActiveOverTimeEffects.TryRemove(skillId, out _);
        return Task.CompletedTask;
    }
}
