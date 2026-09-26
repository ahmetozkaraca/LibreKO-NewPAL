using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

public class MagicOverTimeService(
    SessionManager sessionManager,
    IGameDataService gameDataService,
    ICombatLifecycleService combatLifecycleService,
    ICombatNotificationService combatNotificationService,
    IEventSystemsPacketCoordinator eventSystemsPacketCoordinator,
    IContentCatalogSource catalogSource,
    WorldEventFanout worldEvents,
    TimeProvider timeProvider)
{
    private const byte OverTimeTickSeconds = 2;

    private const int PercentScale = 100;
    private const int ManaDrainCasterShare = 2;
    private const byte EmptyAngerGauge = 0;
    private const int ArmourPenetration = 2;
    private const int ArmourSoftening = 240;

    private static byte AttributeToPartyStatus(byte attribute) => (byte)((MagicAttribute)attribute switch
    {
        MagicAttribute.Disease => PartyStatusIcon.Disease,
        MagicAttribute.Poison => PartyStatusIcon.Poison,
        _ => PartyStatusIcon.OverTimeDamage,
    });

    public async Task ExecuteAsync(
        UserSession caster, MagicData magic, int skillId, int targetId, int[] data, MagicCharge charge)
    {
        if (!MagicTypeLookup.TryResolve(gameDataService.MagicType3Table, magic, skillId, out var type3Data))
        {
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
            return;
        }

        var spendsAnger = (MagicDirectType)type3Data.DirectType == MagicDirectType.AngerExplosion;
        if (spendsAnger && !caster.HasFullAngerGauge)
        {
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
            return;
        }

        var isHeal = (SkillMoral)magic.Moral is SkillMoral.Self or SkillMoral.FriendWithMe
            or SkillMoral.FriendExceptMe or SkillMoral.Party or SkillMoral.PartyAll or SkillMoral.AreaFriend;
        var playerTargets = new List<UserSession>();
        var npcTargets = new List<NpcInstance>();
        ResolveOverTimeTargets(caster, magic, type3Data, targetId, data, isHeal, playerTargets, npcTargets);

        if ((targetId != MagicTargetingService.AreaTargetId && playerTargets.Count == 0 && npcTargets.Count == 0) || !await charge.TryPayAsync())
        {
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
            return;
        }

        if (spendsAnger)
            await eventSystemsPacketCoordinator.UpdateAngerGaugeAsync(caster, EmptyAngerGauge);

        var actualTargetIds = new HashSet<int>();

        foreach (var playerTarget in playerTargets)
        {
            await ApplyOverTimeToPlayerAsync(caster, playerTarget, skillId, type3Data, isHeal);
            actualTargetIds.Add(playerTarget.CharacterId);
        }

        foreach (var npcTarget in npcTargets)
        {
            await ApplyOverTimeToNpcAsync(caster, npcTarget, skillId, type3Data, isHeal);
            actualTargetIds.Add(npcTarget.UniqueId);
        }

        var isAreaEffect = IsAreaEffect(type3Data, targetId, data);

        if (isAreaEffect)
        {
            worldEvents.AreaMagic(caster, skillId, actualTargetIds, data);
            return;
        }

        worldEvents.Magic(caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, targetId, data);
    }

    private void ResolveOverTimeTargets(
        UserSession caster,
        MagicData magic,
        MagicType3Data type3Data,
        int targetId,
        int[] data,
        bool isHeal,
        List<UserSession> playerTargets,
        List<NpcInstance> npcTargets)
    {
        if (type3Data.Radius > 0 && (targetId == MagicTargetingService.AreaTargetId || MagicAreaTargets.HasCentre(data)))
        {
            MagicAreaTargets.Collect(sessionManager, caster, magic.Moral, type3Data.Radius, data, playerTargets, npcTargets);
            return;
        }

        if (isHeal)
        {
            var playerTarget = (SkillMoral)magic.Moral == SkillMoral.Self || targetId == caster.CharacterId
                ? caster
                : sessionManager.GetByCharacterId(targetId);

            if (playerTarget is { Hp: > 0 })
                playerTargets.Add(playerTarget);
            return;
        }

        var directPlayerTarget = sessionManager.GetByCharacterId(targetId);
        if (directPlayerTarget != null && directPlayerTarget.Hp > 0)
        {
            playerTargets.Add(directPlayerTarget);
            return;
        }

        var npcTarget = sessionManager.Regions.GetNpc(targetId);
        if (npcTarget != null && npcTarget.IsAlive && npcTarget.ZoneId == caster.ZoneId
            && NpcHostility.IsAttackableBy(npcTarget, caster))
            npcTargets.Add(npcTarget);
    }

    private async Task ApplyOverTimeToPlayerAsync(
        UserSession caster,
        UserSession target,
        int skillId,
        MagicType3Data type3Data,
        bool isHeal)
    {
        var directType = (MagicDirectType)type3Data.DirectType;

        if (directType is MagicDirectType.Durability
            or MagicDirectType.DurabilityAttack
            or MagicDirectType.Destination)
            return;

        if (isHeal)
        {
            await RestorePlayerAsync(target, type3Data, directType);
        }
        else
        {
            if (target.CharacterId != caster.CharacterId && !PvpRules.CanAttackPlayer(caster, target))
                return;

            if (directType == MagicDirectType.ManaDrain)
            {
                await DrainPlayerManaAsync(caster, target, type3Data);
            }
            else
            {
                var outcome = target.ApplyDamage(GmMode.Taken(target, GmMode.Dealt(caster, target.Hp,
                    CalculateImmediateDamageForPlayer(caster, target, skillId, type3Data, directType))));
                if (outcome.Dealt > 0)
                {
                    target.CombatActions.LastHitTicks = timeProvider.GetUtcNow().UtcTicks;
                    await combatLifecycleService.SendHpChangeAsync(target, caster.CharacterId);
                    await combatLifecycleService.SendPlayerTargetHpAsync(caster, target, outcome.Dealt);

                    if (directType is MagicDirectType.DamageAbsorb or MagicDirectType.PercentDrain)
                        await RestoreCasterHealthAsync(caster, outcome.Dealt);
                }

                if (outcome.Killed)
                {
                    target.ActiveOverTimeEffects.TryRemove(skillId, out _);
                    await combatLifecycleService.HandlePlayerDeathAsync(target, caster);
                    return;
                }

                if (target.Hp <= 0)
                    return;
            }
        }

        var durationTotal = PoisonOf(skillId) is { } poison
            ? -PoisonDamage(caster, poison, target.Stats.TotalAc, isPlayerTarget: true)
            : CalculateTickAmountForPlayer(caster, target, type3Data);
        ScheduleOverTimeEffect(target.ActiveOverTimeEffects, skillId, caster.CharacterId, durationTotal, type3Data.Duration);

        if (!isHeal && durationTotal < 0
            && target.ActiveOverTimeEffects.TryGetValue(skillId, out var applied))
        {
            applied.PartyStatusCode = AttributeToPartyStatus(type3Data.Attribute);
            await combatNotificationService.SendPartyStatusUpdateAsync(target, applied.PartyStatusCode, applied: true);
        }
    }

    private async Task ApplyOverTimeToNpcAsync(
        UserSession caster,
        NpcInstance npc,
        int skillId,
        MagicType3Data type3Data,
        bool isHeal)
    {
        var directType = (MagicDirectType)type3Data.DirectType;

        if (directType is MagicDirectType.Durability
            or MagicDirectType.DurabilityAttack
            or MagicDirectType.Destination
            or MagicDirectType.ManaDrain)
            return;

        if (!isHeal)
            combatLifecycleService.SetNpcAggro(npc, caster);

        var delta = directType is MagicDirectType.HealthPercent or MagicDirectType.PercentDrain
            ? PercentOfHealth(npc.Hp, npc.MaxHp, type3Data.FirstDamage)
            : type3Data.FirstDamage;

        if (delta > 0)
        {
            npc.Heal(delta);
        }
        else if (delta < 0)
        {
            var damage = ScalesWithMagicAttack(directType, skillId)
                ? MagicCombatHelper.GetMagicDamage(caster, npc, -delta, type3Data.Attribute, gameDataService)
                : -delta;
            var outcome = npc.ApplyDamage(GmMode.Dealt(caster, npc.Hp, damage));
            if (outcome.Dealt > 0)
                npc.RecordDamage(caster.CharacterId, outcome.Dealt, caster, id => sessionManager.GetByCharacterId(id));
            await combatLifecycleService.SendNpcTargetHpAsync(caster, npc, outcome.Dealt);

            if (outcome.Killed)
            {
                npc.ActiveOverTimeEffects.TryRemove(skillId, out _);
                await combatLifecycleService.HandleNpcDeathAsync(npc, caster);
                return;
            }

            if (!npc.IsAlive)
                return;
        }

        var durationTotal = PoisonOf(skillId) is { } poison
            ? -PoisonDamage(caster, poison, npc.EffectiveAc, isPlayerTarget: false)
            : CalculateTickAmountForNpc(caster, npc, type3Data);
        ScheduleOverTimeEffect(npc.ActiveOverTimeEffects, skillId, caster.CharacterId, durationTotal, type3Data.Duration);
    }

    private async Task RestorePlayerAsync(UserSession target, MagicType3Data type3Data, MagicDirectType directType)
    {
        if (directType is MagicDirectType.Mana or MagicDirectType.ManaShell or MagicDirectType.ManaPurchase)
        {
            if (type3Data.FirstDamage > 0 && RestoreMana(target, type3Data.FirstDamage))
                await combatLifecycleService.SendMspChangeAsync(target);

            return;
        }

        var restored = directType == MagicDirectType.HealthPercent
            ? PercentOfHealth(target.Hp, target.MaxHp, type3Data.FirstDamage)
            : type3Data.FirstDamage;

        if (restored > 0 && target.Heal(restored) > 0)
            await combatLifecycleService.SendHpChangeAsync(target);
    }

    private static bool RestoreMana(UserSession target, int amount) =>
        target.WithLock(session =>
        {
            if (session.Hp <= 0 || session.Mp >= session.MaxMp)
                return false;

            session.Mp = (short)Math.Min(session.MaxMp, session.Mp + amount);
            return true;
        });

    private async Task RestoreCasterHealthAsync(UserSession caster, int amount)
    {
        if (amount > 0 && caster.Heal(amount) > 0)
            await combatLifecycleService.SendHpChangeAsync(caster);
    }

    private async Task DrainPlayerManaAsync(UserSession caster, UserSession target, MagicType3Data type3Data)
    {
        var drained = target.WithLock(session =>
        {
            var amount = Math.Min((int)session.Mp, Math.Abs(type3Data.FirstDamage));
            if (amount > 0)
                session.Mp = (short)(session.Mp - amount);
            return amount;
        });
        if (drained <= 0)
            return;

        await combatLifecycleService.SendMspChangeAsync(target);
        await RestoreCasterHealthAsync(caster, drained / ManaDrainCasterShare);
    }

    private static int PercentOfHealth(int currentHp, int maxHp, int firstDamage) =>
        firstDamage < PercentScale
            ? firstDamage * currentHp / -PercentScale
            : maxHp * (firstDamage - PercentScale) / PercentScale;

    private static bool ScalesWithMagicAttack(MagicDirectType directType, int skillId) =>
        directType is MagicDirectType.Health or MagicDirectType.DamageAbsorb
        && skillId < MagicSkillRequirement.ItemSkillFirstId;

    private int CalculateImmediateDamageForPlayer(
        UserSession caster,
        UserSession target,
        int skillId,
        MagicType3Data type3Data,
        MagicDirectType directType)
    {
        if (target.BlockMagic)
            return 0;

        if (directType is MagicDirectType.HealthPercent or MagicDirectType.PercentDrain)
            return Math.Max(0, -PercentOfHealth(target.Hp, target.MaxHp, type3Data.FirstDamage));

        if (type3Data.FirstDamage >= 0)
            return 0;

        return ScalesWithMagicAttack(directType, skillId)
            ? MagicCombatHelper.GetMagicDamage(caster, target, Math.Abs(type3Data.FirstDamage), type3Data.Attribute, gameDataService)
            : Math.Abs(type3Data.FirstDamage);
    }

    private int CalculateTickAmountForPlayer(UserSession caster, UserSession target, MagicType3Data type3Data)
    {
        if (type3Data.Duration == 0 || type3Data.TimeDamage == 0)
            return 0;

        if ((MagicDirectType)type3Data.DirectType == MagicDirectType.HealthBooster)
            return type3Data.Duration / OverTimeTickSeconds * ((int)(caster.Level * (1 + caster.Level / 30.0)) + 3);

        if (type3Data.TimeDamage < 0)
        {
            if (target.BlockMagic)
                return 0;

            return (MagicAttribute)type3Data.Attribute != MagicAttribute.Magic
                ? -MagicCombatHelper.GetMagicDamage(caster, target, Math.Abs(type3Data.TimeDamage), type3Data.Attribute, gameDataService)
                : type3Data.TimeDamage;
        }

        return type3Data.TimeDamage;
    }

    private int CalculateTickAmountForNpc(UserSession caster, NpcInstance npc, MagicType3Data type3Data)
    {
        if (type3Data.Duration == 0 || type3Data.TimeDamage == 0)
            return 0;

        if ((MagicDirectType)type3Data.DirectType == MagicDirectType.HealthBooster)
            return type3Data.Duration / OverTimeTickSeconds * ((int)(caster.Level * (1 + caster.Level / 30.0)) + 3);

        if (type3Data.TimeDamage < 0)
        {
            return -MagicCombatHelper.GetMagicDamage(caster, npc, Math.Abs(type3Data.TimeDamage), type3Data.Attribute, gameDataService);
        }

        return type3Data.TimeDamage;
    }

    private CatalogCurse? PoisonOf(int skillId) =>
        catalogSource.Current?.Skills.GetValueOrDefault(skillId)?.Curse is { Kind: CatalogCurseKind.Poison } poison
            ? poison
            : null;

    private static int PoisonDamage(UserSession caster, CatalogCurse poison, int targetAc, bool isPlayerTarget)
    {
        var hitBase = MagicCombatHelper.GetSkillAttackPower(caster, isPlayerTarget) * ArmourPenetration
            / (Math.Max(0, targetAc) + ArmourSoftening);
        return hitBase * poison.Amount * poison.Duration / PercentScale;
    }

    private static void ScheduleOverTimeEffect(
        IDictionary<int, ActiveOverTimeEffect> activeEffects,
        int skillId,
        int casterId,
        int totalAmount,
        byte duration)
    {
        if (duration == 0 || totalAmount == 0)
        {
            activeEffects.Remove(skillId);
            return;
        }

        var tickCountFloat = duration / (float)OverTimeTickSeconds;
        var tickLimit = Math.Max(1, (int)tickCountFloat);
        var tickAmount = (short)(totalAmount / tickCountFloat);
        if (tickAmount == 0)
        {
            activeEffects.Remove(skillId);
            return;
        }

        activeEffects[skillId] = new ActiveOverTimeEffect
        {
            MagicId = skillId,
            CasterId = casterId,
            TickAmount = tickAmount,
            TickIntervalSeconds = OverTimeTickSeconds,
            TickCount = 0,
            TickLimit = (byte)Math.Min(byte.MaxValue, tickLimit),
            NextTickTicks = DateTime.UtcNow.AddSeconds(OverTimeTickSeconds).Ticks
        };
    }

    private static bool IsAreaEffect(MagicType3Data type3Data, int targetId, int[] data) =>
        type3Data.Radius > 0 && (targetId == MagicTargetingService.AreaTargetId || MagicAreaTargets.HasCentre(data));
}
