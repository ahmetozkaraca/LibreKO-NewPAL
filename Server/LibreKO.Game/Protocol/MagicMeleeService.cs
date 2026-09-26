using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public class MagicMeleeService(
    SessionManager sessionManager,
    IGameDataService gameDataService,
    ICombatLifecycleService combatLifecycleService,
    ICombatTactics tactics,
    IOptions<GameServerSettings> settings,
    WorldEventFanout worldEvents,
    TimeProvider timeProvider,
    Microsoft.Extensions.Logging.ILogger<MagicMeleeService> logger)
{

    private const float AreaReach = 6f;
    private const short NoOpening = 0;
    private const short AreaStruckFlag = 1;

    public async Task<bool> ExecuteAsync(
        UserSession caster, MagicData magic, int skillId, int targetId, int[] data, MagicCharge charge)
    {
        if (!MagicTypeLookup.TryResolve(gameDataService.MagicType1Table, magic, skillId, out var type1Data))
        {
            logger.LogWarning("Type1 TryResolve FAILED: {Name} skill={SkillId} etc={Etc} tableCount={Count}",
                caster.Name, skillId, magic.Etc, gameDataService.MagicType1Table.Count);
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
            return false;
        }

        int finalDamage;
        if (targetId == MagicTargetingService.AreaTargetId)
        {
            if (type1Data.HitType != 0 || !await charge.TryPayAsync())
            {
                await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
                return false;
            }

            finalDamage = await StrikeAreaAsync(caster, type1Data, data);
            if (data.Length > 1)
                data[1] = AreaStruckFlag;
        }
        else
        {
            var target = sessionManager.GetByCharacterId(targetId);
            if (target != null)
            {
                if (!PvpRules.CanAttackPlayer(caster, target) || !await charge.TryPayAsync())
                {
                    await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
                    return false;
                }

                var opening = tactics.ClaimOpening(caster, skillId, target);
                finalDamage = await StrikePlayerAsync(caster, type1Data, target, opening.Hit);
                await tactics.ReportOpeningAsync(caster, targetId, opening);
            }
            else
            {
                var npcTarget = sessionManager.Regions.GetNpc(targetId);
                if (npcTarget == null || !npcTarget.IsAlive || npcTarget.ZoneId != caster.ZoneId
                    || !NpcHostility.IsAttackableBy(npcTarget, caster))
                {
                    logger.LogWarning("Type1 NPC target fail: {Name} skill={SkillId} targetId={TargetId} found={Found} alive={Alive} attackable={Attackable}",
                        caster.Name, skillId, targetId,
                        npcTarget != null, npcTarget?.IsAlive, npcTarget?.IsAttackable);
                    await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
                    return false;
                }

                if (!await charge.TryPayAsync())
                {
                    await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
                    return false;
                }

                var opening = tactics.ClaimOpening(caster, skillId, npcTarget);
                finalDamage = await StrikeNpcAsync(caster, type1Data, npcTarget, opening.Hit);
                await tactics.ReportOpeningAsync(caster, targetId, opening);
            }
        }

        data[3] = (short)(finalDamage == 0 ? -100 : 0);
        worldEvents.Magic(caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, targetId, data);
        return finalDamage > 0;
    }

    private async Task<int> StrikeAreaAsync(UserSession caster, MagicType1Data type1Data, int[] data)
    {
        float centreX = data.Length > 0 && data[0] != 0 ? data[0] : caster.X;
        float centreZ = data.Length > 2 && data[2] != 0 ? data[2] : caster.Z;
        float reachSq = AreaReach * AreaReach;
        var total = 0;

        foreach (var npc in sessionManager.Regions.GetNearbyNpcs(caster).ToList())
        {
            if (!npc.IsAlive || npc.ZoneId != caster.ZoneId || !NpcHostility.IsAttackableBy(npc, caster))
                continue;
            if (!WithinReach(npc.X, npc.Z, centreX, centreZ, reachSq))
                continue;
            total += await StrikeNpcAsync(caster, type1Data, npc, NoOpening);
        }

        var struck = new HashSet<int>();
        var victims = new List<UserSession>();
        foreach (var player in sessionManager.Regions.GetNearbyUsers(caster))
        {
            if (player.CharacterId == caster.CharacterId || player.Hp <= 0 || !PvpRules.CanAttackPlayer(caster, player))
                continue;
            if (WithinReach(player.X, player.Z, centreX, centreZ, reachSq) && struck.Add(player.CharacterId))
                victims.Add(player);
        }

        foreach (var victim in victims)
        {
            if (PvpRules.CanAttackPlayer(caster, victim))
                total += await StrikePlayerAsync(caster, type1Data, victim, NoOpening);
        }

        return total;
    }

    private static bool WithinReach(float x, float z, float centreX, float centreZ, float reachSq)
    {
        var dx = x - centreX;
        var dz = z - centreZ;
        return dx * dx + dz * dz <= reachSq;
    }

    private async Task<int> StrikePlayerAsync(UserSession caster, MagicType1Data type1Data, UserSession target, short openingHit)
    {
        if (tactics.Misses(caster) || await tactics.TryAvoidAsync(target))
            return 0;

        var (finalDamage, evaded) = CalculateMeleeDamage(
            caster,
            type1Data,
            target.Stats.TotalAc,
            target.Stats.TotalEvasionrate,
            isPlayerTarget: true,
            openingHit);
        if (evaded)
            await tactics.NoteDodgeAsync(target);
        if (finalDamage > 0)
            finalDamage = CombatUtils.ApplyWeaponTypeResistance(finalDamage, caster, target, gameDataService);
        if (!target.BlockPhysical)
            finalDamage += PlayerBonusDamage(type1Data.AddDamage, caster.ZoneId);

        var outcome = target.ApplyDamage(GmMode.Taken(target, GmMode.Dealt(caster, target.Hp,
            Math.Min(finalDamage, CombatUtils.MaxDamage))));
        if (outcome.Dealt > 0)
        {
            target.CombatActions.LastHitTicks = timeProvider.GetUtcNow().UtcTicks;
            await combatLifecycleService.SendHpChangeAsync(target);
            await combatLifecycleService.SendPlayerTargetHpAsync(caster, target, outcome.Dealt);
            await tactics.LeechAsync(caster, outcome.Dealt, type1Data.Id);
        }

        if (outcome.Killed)
            await combatLifecycleService.HandlePlayerDeathAsync(target, caster);

        return outcome.Dealt;
    }

    private async Task<int> StrikeNpcAsync(UserSession caster, MagicType1Data type1Data, NpcInstance npcTarget, short openingHit)
    {
        combatLifecycleService.SetNpcAggro(npcTarget, caster);
        if (tactics.Misses(caster))
            return 0;

        var (finalDamage, _) = CalculateMeleeDamage(
            caster,
            type1Data,
            npcTarget.EffectiveAc,
            Math.Max(1f, npcTarget.EvadeRate),
            isPlayerTarget: false,
            openingHit);
        finalDamage += type1Data.AddDamage;
        var outcome = npcTarget.ApplyDamage(
            GmMode.Dealt(caster, npcTarget.Hp, Math.Min(finalDamage, CombatUtils.MaxDamage)));
        if (outcome.Dealt > 0)
        {
            npcTarget.RecordDamage(caster.CharacterId, outcome.Dealt, caster, id => sessionManager.GetByCharacterId(id));
            await combatLifecycleService.SendNpcTargetHpAsync(caster, npcTarget, outcome.Dealt);
            await tactics.LeechAsync(caster, outcome.Dealt, type1Data.Id);
        }

        if (outcome.Killed)
            await combatLifecycleService.HandleNpcDeathAsync(npcTarget, caster);

        return outcome.Dealt;
    }

    private const int WarZoneBonusDivisor = 2;
    private const int PeaceZoneBonusDivisor = 3;

    private int PlayerBonusDamage(short addDamage, byte zoneId) =>
        !settings.Value.PlayStyles.DividesTrueDamageAgainstPlayers
            ? addDamage
            : addDamage / (BattleZoneManager.IsBattleZone(zoneId) || BattleZoneManager.IsPvpZone(zoneId)
                ? WarZoneBonusDivisor
                : PeaceZoneBonusDivisor);

    private static (int Damage, bool Evaded) CalculateMeleeDamage(
        UserSession caster,
        MagicType1Data type1Data,
        int targetAc,
        float targetEvasion,
        bool isPlayerTarget,
        short openingHit)
    {
        targetAc = Math.Max(0, targetAc);
        var tempAp = MagicCombatHelper.GetSkillAttackPower(caster, isPlayerTarget);
        var tempHitB = (tempAp * 200 / 100) / (targetAc + 240);

        AttackHitResult result;
        if (type1Data.HitType != 0)
        {
            result = type1Data.HitRate <= Random.Shared.Next(0, 101) ? AttackHitResult.Fail : AttackHitResult.Success;
        }
        else
        {
            var rate = (caster.Stats.TotalHitrate / Math.Max(1f, targetEvasion)) * (type1Data.HitRate / 100.0f);
            result = CombatUtils.GetHitRate(rate);
        }

        if (result == AttackHitResult.Fail)
            return (0, type1Data.HitType == 0);

        var tempHit = (int)(tempHitB * ((type1Data.Hit + openingHit) / 100.0f));
        var random = Random.Shared.Next(0, Math.Max(1, tempHit));
        return ((int)(tempHit + 0.3f * random + 0.99f), false);
    }
}
