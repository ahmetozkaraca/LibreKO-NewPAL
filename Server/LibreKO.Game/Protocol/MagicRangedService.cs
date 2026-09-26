using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

public class MagicRangedService(
    SessionManager sessionManager,
    IGameDataService gameDataService,
    ICombatLifecycleService combatLifecycleService,
    ICombatTactics tactics,
    WorldEventFanout worldEvents,
    TimeProvider timeProvider)
{
    public async Task<bool> ExecuteAsync(
        UserSession caster, MagicData magic, int skillId, int targetId, int[] data, MagicCharge charge)
    {
        if (!MagicTypeLookup.TryResolve(gameDataService.MagicType2Table, magic, skillId, out var type2Data))
        {
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
            return false;
        }

        var finalDamage = 0;
        var target = sessionManager.GetByCharacterId(targetId);
        if (target != null)
        {
            if (!PvpRules.CanAttackPlayer(caster, target) || !await charge.TryPayAsync())
            {
                await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
                return false;
            }

            var (damage, evaded) = tactics.Misses(caster) || await tactics.TryAvoidAsync(target)
                ? (0, false)
                : CalculateRangedDamage(
                    caster,
                    type2Data,
                    target.Stats.TotalAc,
                    target.Stats.TotalEvasionrate,
                    isPlayerTarget: true);
            if (evaded)
                await tactics.NoteDodgeAsync(target);
            if (damage > 0)
                damage = CombatUtils.ApplyWeaponTypeResistance(damage, caster, target, gameDataService);

            var outcome = target.ApplyDamage(GmMode.Taken(target, GmMode.Dealt(caster, target.Hp,
                Math.Min(damage, CombatUtils.MaxDamage))));
            finalDamage = outcome.Dealt;
            if (outcome.Dealt > 0)
            {
                target.CombatActions.LastHitTicks = timeProvider.GetUtcNow().UtcTicks;
                await combatLifecycleService.SendHpChangeAsync(target);
                await combatLifecycleService.SendPlayerTargetHpAsync(caster, target, outcome.Dealt);
            }

            if (outcome.Killed)
                await combatLifecycleService.HandlePlayerDeathAsync(target, caster);
        }
        else
        {
            var npcTarget = sessionManager.Regions.GetNpc(targetId);
            if (npcTarget != null && npcTarget.IsAlive && !NpcHostility.IsAttackableBy(npcTarget, caster))
            {
                await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
                return false;
            }

            if (npcTarget == null || !npcTarget.IsAlive || npcTarget.ZoneId != caster.ZoneId)
            {
                Echo(caster, skillId, targetId, data, 0);
                return false;
            }

            if (!await charge.TryPayAsync())
            {
                await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
                return false;
            }

            combatLifecycleService.SetNpcAggro(npcTarget, caster);
            var (damage, _) = tactics.Misses(caster)
                ? (0, false)
                : CalculateRangedDamage(
                    caster,
                    type2Data,
                    npcTarget.EffectiveAc,
                    Math.Max(1f, npcTarget.EvadeRate),
                    isPlayerTarget: false);
            var outcome = npcTarget.ApplyDamage(
                GmMode.Dealt(caster, npcTarget.Hp, Math.Min(damage, CombatUtils.MaxDamage)));
            finalDamage = outcome.Dealt;
            if (outcome.Dealt > 0)
            {
                npcTarget.RecordDamage(caster.CharacterId, outcome.Dealt, caster, id => sessionManager.GetByCharacterId(id));
                await combatLifecycleService.SendNpcTargetHpAsync(caster, npcTarget, outcome.Dealt);
            }

            if (outcome.Killed)
                await combatLifecycleService.HandleNpcDeathAsync(npcTarget, caster);
        }

        Echo(caster, skillId, targetId, data, finalDamage);
        return finalDamage > 0;
    }

    private void Echo(UserSession caster, int skillId, int targetId, int[] data, int finalDamage)
    {
        data[3] = (short)(finalDamage == 0 ? -100 : 0);
        worldEvents.Magic(caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, targetId, data);
    }

    private static (int Damage, bool Evaded) CalculateRangedDamage(
        UserSession caster,
        MagicType2Data type2Data,
        int targetAc,
        float targetEvasion,
        bool isPlayerTarget)
    {
        targetAc = Math.Max(0, targetAc);
        var tempAp = MagicCombatHelper.GetSkillAttackPower(caster, isPlayerTarget);
        var tempHitB = (tempAp * 200 / 100) / (targetAc + 240);

        AttackHitResult result;
        if (type2Data.HitType is 1 or 2)
        {
            result = type2Data.HitRate <= Random.Shared.Next(0, 101) ? AttackHitResult.Fail : AttackHitResult.Success;
        }
        else
        {
            var rate = (caster.Stats.TotalHitrate / Math.Max(1f, targetEvasion)) * (type2Data.HitRate / 100.0f);
            result = CombatUtils.GetHitRate(rate);
        }

        if (result == AttackHitResult.Fail)
            return (0, type2Data.HitType == 0);

        var tempHit = type2Data.HitType == 1
            ? (int)(tempAp * (type2Data.AddDamage / 100.0f) / MagicCombatHelper.PercentScale)
            : (int)(tempHitB * (type2Data.AddDamage / 100.0f));

        var random = Random.Shared.Next(0, Math.Max(1, tempHit));
        return ((int)(tempHit * 0.6f + random + 0.99f), false);
    }
}
