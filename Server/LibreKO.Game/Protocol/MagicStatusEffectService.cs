using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;

using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.Protocol;

public interface IMagicStatusEffectService
{
    Task ExecuteAsync(
        UserSession caster, MagicData magic, MagicSkillType skillType, int skillId, int targetId,
        int[] data, MagicCharge charge, bool isPrimary = true);
    Task CancelAsync(UserSession session, int skillId);
}

public class MagicStatusEffectService(
    SessionManager sessionManager,
    IGameDataService gameDataService,
    IMagicItemUsageService magicItemUsageService,
    ICombatNotificationService combatNotificationService,
    IUserNotificationService userNotificationService,
    IPlayerProgressionService playerProgressionService,
    IStealthService stealthService,
    WorldEventFanout worldEvents,
    INpcSummonService npcSummonService,
    INpcLifecycleService npcLifecycleService,
    IPetService petService,
    ILogger<MagicStatusEffectService> logger) : IMagicStatusEffectService
{
    private const int SkillSucceeded = 1;
    private const int PercentRoll = 100;
    private const int CurseReflectChance = 25;
    private const int NoStones = 0;
    private const int PetEffectNoDuration = -1;
    private const byte DamageOverTimeCured = 200;

    public Task ExecuteAsync(
        UserSession caster, MagicData magic, MagicSkillType skillType, int skillId, int targetId,
        int[] data, MagicCharge charge, bool isPrimary = true) =>
        skillType switch
        {
            MagicSkillType.Buff => ExecuteBuffAsync(caster, magic, skillId, targetId, data, charge, isPrimary),
            MagicSkillType.Special => ExecuteSpecialAsync(caster, magic, skillId, targetId, charge),
            MagicSkillType.Transform => ExecuteTransformAsync(caster, magic, skillId, targetId, charge),
            MagicSkillType.Stealth => ExecuteStealthAsync(caster, magic, skillId, targetId, data, charge),
            _ => Task.CompletedTask
        };

    public async Task CancelAsync(UserSession session, int skillId)
    {
        if (session.Pet is { IsSummoned: true } && SummonsPet(skillId))
        {
            await petService.DismissAsync(session);
            return;
        }

        var magicRow = gameDataService.GetMagic(skillId);
        var cancelled = session.WithLock<(ActiveBuff? Buff, bool EndsTransformation)>(s =>
        {
            if (!s.ActiveBuffs.TryRemove(skillId, out var buff))
                return (null, false);

            var wasTransformed = s.IsTransformed;
            s.RebuildSpecialStates(gameDataService);
            s.RecalculateStatsWithBuffs(gameDataService);
            return (buff, wasTransformed && !s.IsTransformed);
        });

        if (cancelled.Buff == null)
            return;

        if (magicRow?.PrimaryType == MagicSkillType.Transform && cancelled.EndsTransformation)
            await AnnounceTransformationEndAsync(session);

        await userNotificationService.SendStatUpdateAsync(session);

        if (magicRow?.HasType(MagicSkillType.Stealth) == true
            && MagicTypeLookup.TryResolve(
                gameDataService.MagicType9Table, magicRow, skillId, out var expiredType9))
        {
            if ((MagicStealthType)expiredType9.StateChange == MagicStealthType.GuardSummon)
                await DismissGuardAsync(session);
            await stealthService.EndAsync(session, (MagicStealthType)expiredType9.StateChange);
            if (magicRow.PrimaryType == MagicSkillType.Stealth)
                return;
        }

        var removedBuff = cancelled.Buff;
        if (magicRow?.PrimaryType == MagicSkillType.Buff && removedBuff.BuffType != BuffType.None)
        {
            await session.Client.SendPacket(
                MagicProcessPacketWriter.CreateDurationExpired((byte)removedBuff.BuffType));

            // Drop the party-panel status icon on natural debuff expiry.
            var statusType = GetPartyStatusCode(removedBuff.BuffType);
            if (statusType > 0)
                await combatNotificationService.SendPartyStatusUpdateAsync(session, statusType, applied: false);
            return;
        }

        await session.Client.SendPacket(MagicProcessPacketWriter.Create(
            MagicProcessOpcode.DurationExpired, skillId, session.CharacterId, session.CharacterId));
    }

    private static bool IsTransformationClassAllowed(short classId, short allowedClasses)
    {
        if (allowedClasses == 0)
            return true;

        var digit = ClassIdHelper.IsWarrior(classId) ? allowedClasses / 1000
            : ClassIdHelper.IsRogue(classId) ? allowedClasses % 1000 / 100
            : ClassIdHelper.IsMage(classId) ? allowedClasses % 100 / 10
            : allowedClasses % 10;

        return digit == 1;
    }

    private async Task AnnounceTransformationEndAsync(UserSession session)
    {
        worldEvents.Share(
            session,
            MovementPacketWriter.Transformation(
                session.CharacterId, (byte)StateChangeType.Transformation, NotTransformed));

        await session.Client.SendPacket(MagicProcessPacketWriter.CreateCancelTransformation());
    }

    private const int NotTransformed = 0;

    private enum BuffOutcome
    {
        Applied,
        Refused,
        Skipped,
    }

    private const float NpcDebuffReachSlack = 3f;

    private async Task ExecuteBuffAsync(
        UserSession caster, MagicData magic, int skillId, int targetId, int[] data, MagicCharge charge,
        bool isPrimary)
    {
        if (!MagicTypeLookup.TryResolve(gameDataService.MagicType4Table, magic, skillId, out var type4Data))
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        var isDebuff = !MagicBuffClassifier.IsBuff(type4Data);

        if (targetId == MagicTargetingService.AreaTargetId && (SkillMoral)magic.Moral != SkillMoral.Self)
        {
            await ExecuteAreaBuffAsync(caster, magic, skillId, type4Data, isDebuff, data, charge, isPrimary);
            return;
        }

        if (isDebuff
            && sessionManager.GetByCharacterId(targetId) == null
            && sessionManager.Regions.GetNpc(targetId) is { } npcTarget)
        {
            await ExecuteNpcDebuffAsync(caster, magic, skillId, npcTarget, type4Data, data, charge, isPrimary);
            return;
        }

        var target = ResolveBuffTarget(caster, magic, targetId);
        var buffType = (BuffType)type4Data.BuffType;
        var cursesAnother = isDebuff && target != null && target.CharacterId != caster.CharacterId;

        if (target == null
            || (cursesAnother && (!PvpRules.CanAttackPlayer(caster, target) || !stealthService.CanTarget(caster, target)))
            || (!isDebuff && HoldsBuffOfType(target, buffType))
            || !await charge.TryPayAsync())
        {
            if (isPrimary)
                await SendMagicFailAsync(caster, skillId);
            return;
        }

        var (outcome, affected) = await ApplyBuffToPlayerAsync(caster, target, magic, skillId, type4Data, isDebuff, isPrimary);
        if (outcome != BuffOutcome.Applied)
        {
            if (outcome == BuffOutcome.Refused && isPrimary)
                await SendMagicFailAsync(caster, skillId);
            return;
        }

        AnnounceBuff(caster, affected.CharacterId, skillId, type4Data, data);
    }

    private async Task ExecuteAreaBuffAsync(
        UserSession caster, MagicData magic, int skillId, MagicType4Data type4Data, bool isDebuff,
        int[] data, MagicCharge charge, bool isPrimary)
    {
        if (!await charge.TryPayAsync())
        {
            if (isPrimary)
                await SendMagicFailAsync(caster, skillId);
            return;
        }

        var moral = (SkillMoral)magic.Moral;
        var centreX = AreaCoordinate(data[0], caster.X);
        var centreZ = AreaCoordinate(data[2], caster.Z);
        var applied = false;

        foreach (var player in AreaPlayers(caster, moral, type4Data.Radius, centreX, centreZ).ToList())
        {
            var (outcome, affected) = await ApplyBuffToPlayerAsync(caster, player, magic, skillId, type4Data, isDebuff, isPrimary);
            if (outcome != BuffOutcome.Applied)
                continue;

            applied = true;
            AnnounceBuff(caster, affected.CharacterId, skillId, type4Data, data);
        }

        if (isDebuff && IsHostileMoral(moral))
        {
            foreach (var npc in AreaNpcs(caster, type4Data.Radius + NpcDebuffReachSlack, centreX, centreZ).ToList())
            {
                if (!TryDebuffNpc(caster, magic, npc, skillId, type4Data))
                    continue;

                applied = true;
                AnnounceBuff(caster, npc.UniqueId, skillId, type4Data, data);
            }
        }

        if (isPrimary && (!applied || moral >= SkillMoral.All))
        {
            worldEvents.Magic(
                caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, MagicTargetingService.AreaTargetId, data);
        }
    }

    private async Task ExecuteNpcDebuffAsync(
        UserSession caster, MagicData magic, int skillId, NpcInstance npc, MagicType4Data type4Data,
        int[] data, MagicCharge charge, bool isPrimary)
    {
        if (!IsHostileMoral((SkillMoral)magic.Moral)
            || !NpcDebuffs.Affects((BuffType)type4Data.BuffType)
            || !IsDebuffableNpc(npc, caster)
            || !await charge.TryPayAsync()
            || !TryDebuffNpc(caster, magic, npc, skillId, type4Data))
        {
            if (isPrimary)
                await SendMagicFailAsync(caster, skillId);
            return;
        }

        AnnounceBuff(caster, npc.UniqueId, skillId, type4Data, data);
    }

    private static bool TryDebuffNpc(
        UserSession caster, MagicData magic, NpcInstance npc, int skillId, MagicType4Data type4Data)
    {
        if (!IsDebuffableNpc(npc, caster) || !LandsDebuff(magic))
            return false;

        return npc.Debuffs.TryApply(skillId, type4Data, DateTime.UtcNow.Ticks);
    }

    private async Task<(BuffOutcome Outcome, UserSession Target)> ApplyBuffToPlayerAsync(
        UserSession caster, UserSession target, MagicData magic, int skillId, MagicType4Data type4Data,
        bool isDebuff, bool isPrimary)
    {
        var buffType = (BuffType)type4Data.BuffType;

        if (isDebuff)
        {
            if (target.CharacterId == caster.CharacterId)
            {
                if (IsHostileMoral((SkillMoral)magic.Moral))
                    return (BuffOutcome.Skipped, target);
            }
            else
            {
                if (target.BlockCurses)
                    return (BuffOutcome.Refused, target);

                if (target.ReflectCurses && Random.Shared.Next(PercentRoll) < CurseReflectChance)
                    target = caster;

                if (!LandsOnPlayer(caster, target, magic, buffType, isPrimary))
                    return (BuffOutcome.Refused, target);
            }
        }

        if ((buffType == BuffType.Speed || type4Data.Speed > 100)
            && (target.ActiveBuffs.Values.Any(b => b.BuffType == BuffType.FragmentOfManes && !b.IsExpired)
                || caster.ActiveBuffs.Values.Any(b => b.BuffType == BuffType.FragmentOfManes && !b.IsExpired)))
            return (BuffOutcome.Refused, target);

        if (buffType == BuffType.FragmentOfManes)
        {
            var activeSpeedBuffs = target.ActiveBuffs
                .Where(kvp => (kvp.Value.BuffType == BuffType.Speed || kvp.Value.BuffType == BuffType.Speed2 || kvp.Value.BonusSpeed > 100) && !kvp.Value.IsExpired)
                .Select(kvp => kvp.Key)
                .ToList();
            foreach (var speedSkillId in activeSpeedBuffs)
                await CancelAsync(target, speedSkillId);
        }

        var buff = new ActiveBuff
        {
            MagicId = skillId,
            CasterId = caster.CharacterId,
            Duration = type4Data.Duration,
            ExpireTicks = DateTime.UtcNow.AddSeconds(type4Data.Duration).Ticks,
            BuffType = buffType,
            SpecialAmount = type4Data.SpecialAmount > 0 ? type4Data.SpecialAmount : type4Data.ExpPct,
            BonusAc = type4Data.Ac,
            BonusAcPct = type4Data.AcPct,
            BonusAttack = type4Data.Attack,
            BonusMagicAttack = type4Data.MagicAttack,
            BonusMaxHp = type4Data.MaxHP,
            BonusMaxHpPct = type4Data.MaxHPPct,
            BonusMaxMp = type4Data.MaxMP,
            BonusMaxMpPct = type4Data.MaxMPPct,
            BonusHitRate = type4Data.HitRate,
            BonusAvoidRate = type4Data.AvoidRate,
            BonusStr = type4Data.Str,
            BonusSta = type4Data.Sta,
            BonusDex = type4Data.Dex,
            BonusIntel = type4Data.Intel,
            BonusCha = type4Data.Cha,
            BonusFireR = type4Data.FireR,
            BonusColdR = type4Data.ColdR,
            BonusLightningR = type4Data.LightningR,
            BonusMagicR = type4Data.MagicR,
            BonusPoisonR = type4Data.PoisonR,
            BonusDiseaseR = type4Data.DiseaseR,
            BonusSpeed = type4Data.Speed,
            BonusAttackSpeed = type4Data.AttackSpeed
        };

        var applied = target.WithLock(recipient =>
        {
            if (recipient.Hp <= 0 || (!isDebuff && HoldsBuffOfType(recipient, buffType)))
                return false;

            if (isDebuff && buffType != BuffType.None)
            {
                foreach (var existing in recipient.ActiveBuffs
                    .Where(entry => entry.Value.BuffType == buffType && !entry.Value.IsExpired)
                    .Select(entry => entry.Key)
                    .ToList())
                {
                    recipient.ActiveBuffs.TryRemove(existing, out _);
                }
            }

            recipient.ActiveBuffs[skillId] = buff;
            recipient.RecalculateStatsWithBuffs(gameDataService);
            return true;
        });

        if (!applied)
            return (BuffOutcome.Refused, target);

        logger.LogDebug("Buff {SkillId} applied to {Name} type={BuffType} duration={Duration}s",
            skillId, target.Name, buffType, type4Data.Duration);

        await userNotificationService.SendStatUpdateAsync(target);

        var statusType = GetPartyStatusCode(buffType);
        if (statusType > 0 && isDebuff)
            await combatNotificationService.SendPartyStatusUpdateAsync(target, statusType, applied: true);

        return (BuffOutcome.Applied, target);
    }

    private static bool HoldsBuffOfType(UserSession session, BuffType buffType) =>
        buffType != BuffType.None
        && session.ActiveBuffs.Any(entry => entry.Value.BuffType == buffType && !entry.Value.IsExpired);

    private static bool LandsDebuff(MagicData magic) =>
        magic.SuccessRate is 0 or >= PercentRoll || Random.Shared.Next(PercentRoll) < magic.SuccessRate;

    private static bool LandsOnPlayer(
        UserSession caster, UserSession target, MagicData magic, BuffType buffType, bool isPrimary)
    {
        if (!StatusEffectChance.LocksMovement(buffType) || magic.PrimaryType == MagicSkillType.Melee)
            return LandsDebuff(magic);

        return IsExtendedRow(magic, isPrimary)
            || StatusEffectChance.Lands(caster, target, buffType, StatusEffectChance.StatusChance);
    }

    private static bool IsExtendedRow(MagicData magic, bool isPrimary) =>
        !isPrimary && magic.PrimaryType == MagicSkillType.Buff;

    private void AnnounceBuff(
        UserSession caster, int targetId, int skillId, MagicType4Data type4Data, int[] data) =>
        worldEvents.Magic(
            caster,
            MagicProcessOpcode.Effecting,
            skillId,
            caster.CharacterId,
            targetId,
            [data[0], SkillSucceeded, data[2], type4Data.Duration, data[4], type4Data.Speed, data[6]]);

    private IEnumerable<UserSession> AreaPlayers(
        UserSession caster, SkillMoral moral, float radius, float centreX, float centreZ)
    {
        foreach (var player in sessionManager.Regions.GetNearbyUsers(caster).Prepend(caster))
        {
            if (player.Hp <= 0 || player.ZoneId != caster.ZoneId || !AcceptsAreaPlayer(caster, player, moral))
                continue;

            if (WithinRadius(player.X, player.Z, centreX, centreZ, radius))
                yield return player;
        }
    }

    private IEnumerable<NpcInstance> AreaNpcs(UserSession caster, float radius, float centreX, float centreZ)
    {
        foreach (var npc in sessionManager.Regions.GetNearbyNpcs(caster))
        {
            if (IsDebuffableNpc(npc, caster) && WithinRadius(npc.X, npc.Z, centreX, centreZ, radius))
                yield return npc;
        }
    }

    private static bool AcceptsAreaPlayer(UserSession caster, UserSession player, SkillMoral moral)
    {
        var isCaster = player.CharacterId == caster.CharacterId;
        return moral switch
        {
            SkillMoral.Party or SkillMoral.PartyAll => isCaster
                || (caster.IsInParty && player.PartyIndex == caster.PartyIndex),
            SkillMoral.AreaFriend or SkillMoral.SelfArea or SkillMoral.FriendWithMe or SkillMoral.FriendExceptMe
                => isCaster || !PvpRules.IsEnemy(caster, player),
            SkillMoral.AreaAll => isCaster || PvpRules.CanAttackPlayer(caster, player),
            _ => !isCaster && PvpRules.CanAttackPlayer(caster, player),
        };
    }

    private static bool IsHostileMoral(SkillMoral moral) =>
        moral is SkillMoral.Enemy or SkillMoral.AreaEnemy or SkillMoral.Npc;

    private static bool IsDebuffableNpc(NpcInstance npc, UserSession caster) =>
        npc.IsAlive && npc.ZoneId == caster.ZoneId && NpcHostility.IsAttackableBy(npc, caster);

    private static bool WithinRadius(float x, float z, float centreX, float centreZ, float radius)
    {
        if (radius <= 0)
            return true;

        var dx = x - centreX;
        var dz = z - centreZ;
        return dx * dx + dz * dz <= radius * radius;
    }

    private static float AreaCoordinate(int value, float fallback) => value == 0 ? fallback : value;

    private UserSession? ResolveBuffTarget(UserSession caster, MagicData magic, int targetId)
    {
        if ((SkillMoral)magic.Moral == SkillMoral.Self || targetId == MagicTargetingService.AreaTargetId || targetId == caster.CharacterId)
            return caster;

        return sessionManager.GetByCharacterId(targetId);
    }

    private async Task ExecuteSpecialAsync(
        UserSession caster, MagicData magic, int skillId, int targetId, MagicCharge charge)
    {
        if (!MagicTypeLookup.TryResolve(gameDataService.MagicType5Table, magic, skillId, out var type5Data))
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        var special = (SpecialMagicType)type5Data.Type;

        if (targetId == MagicTargetingService.AreaTargetId && IsCleanse(special))
        {
            if (!await charge.TryPayAsync())
            {
                await SendMagicFailAsync(caster, skillId);
                return;
            }

            foreach (var member in AreaPlayers(caster, (SkillMoral)magic.Moral, 0, caster.X, caster.Z).ToList())
            {
                await CleanseAsync(member, special);
                worldEvents.Magic(
                    caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, member.CharacterId, [0, SkillSucceeded]);
            }
            return;
        }

        var target = special is SpecialMagicType.ResurrectionSelf or SpecialMagicType.LifeCrystal
            ? caster
            : sessionManager.GetByCharacterId(targetId);
        if (target == null)
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        if (special is SpecialMagicType.Resurrection or SpecialMagicType.ResurrectionSelf or SpecialMagicType.LifeCrystal)
        {
            await ResurrectAsync(caster, magic, skillId, target, type5Data, charge);
            return;
        }

        if (!await charge.TryPayAsync())
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        switch (special)
        {
            case SpecialMagicType.RemoveDot:
            case SpecialMagicType.RemoveBuff:
            case SpecialMagicType.RemoveBless:
                await CleanseAsync(target, special);
                break;
        }

        worldEvents.Magic(caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, targetId, [0, 1]);
    }

    private async Task ResurrectAsync(
        UserSession caster, MagicData magic, int skillId, UserSession target, MagicType5Data type5Data,
        MagicCharge charge)
    {
        var stones = (SpecialMagicType)type5Data.Type == SpecialMagicType.Resurrection
            && magic.UseItem != 0
            && type5Data.NeedStone > NoStones
                ? type5Data.NeedStone
                : NoStones;

        if (!target.TryClaimRevival())
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        (bool Revived, long Lost, IReadOnlyList<int> Stones) revival;
        try
        {
            revival = target.WithLock(corpse => CanRevive(corpse, magic.UseItem, stones))
                && await charge.TryPayAsync()
                    ? target.WithLock(corpse => Revive(corpse, magic.UseItem, stones))
                    : (false, 0L, []);
        }
        finally
        {
            target.ReleaseRevival();
        }

        if (!revival.Revived)
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        await magicItemUsageService.SendItemChangesAsync(target, revival.Stones);

        var recovered = revival.Lost > 0 && type5Data.ExpRecover > 0
            ? revival.Lost * type5Data.ExpRecover / MagicCombatHelper.PercentScale
            : 0;
        if (recovered > 0)
            await playerProgressionService.ChangeExperienceAsync(target, recovered);

        await combatNotificationService.SendHpChangeAsync(target);
        await combatNotificationService.SendMspChangeAsync(target);

        worldEvents.Magic(
            target, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, target.CharacterId, [0, 1], changesState: true);
    }

    private (bool Revived, long Lost, IReadOnlyList<int> Stones) Revive(UserSession corpse, int stoneItem, int stones)
    {
        if (!CanRevive(corpse, stoneItem, stones))
            return (false, 0L, []);

        var taken = stones > NoStones ? magicItemUsageService.TakeItem(corpse, stoneItem, stones) : [];
        var lost = corpse.DeathExpLoss;
        corpse.Hp = corpse.MaxHp;
        corpse.Mp = 0;
        corpse.DeathExpLoss = 0;
        return (true, lost, taken);
    }

    private bool CanRevive(UserSession corpse, int stoneItem, int stones) =>
        corpse.Hp <= 0 && (stones <= NoStones || magicItemUsageService.CanUseItem(corpse, stoneItem, stones));

    private static bool IsCleanse(SpecialMagicType special) =>
        special is SpecialMagicType.RemoveDot or SpecialMagicType.RemoveBuff or SpecialMagicType.RemoveBless;

    private async Task CleanseAsync(UserSession target, SpecialMagicType special)
    {
        if (special == SpecialMagicType.RemoveDot)
        {
            var harmful = target.ActiveOverTimeEffects
                .Where(kv => kv.Value.TickAmount < 0)
                .ToList();
            if (harmful.Count == 0) return;

            var clearedCodes = harmful
                .Select(kv => kv.Value.PartyStatusCode)
                .Where(c => c > 0)
                .Distinct()
                .ToList();

            foreach (var (id, _) in harmful)
                target.ActiveOverTimeEffects.TryRemove(id, out _);

            await target.Client.SendPacket(MagicProcessPacketWriter.CreateDurationExpired(DamageOverTimeCured));

            foreach (var code in clearedCodes)
                await combatNotificationService.SendPartyStatusUpdateAsync(target, code, applied: false);
            return;
        }

        if (await ClearDebuffsAsync(target))
            await userNotificationService.SendStatUpdateAsync(target);
    }

    private async Task<bool> ClearDebuffsAsync(UserSession target)
    {
        var removed = target.WithLock(session =>
        {
            var debuffIds = session.ActiveBuffs
                .Where(kv => kv.Value.CasterId != session.CharacterId && kv.Value.BuffType != BuffType.None)
                .Select(kv => kv.Key)
                .ToList();

            var cleared = new List<ActiveBuff>();
            foreach (var id in debuffIds)
                if (session.ActiveBuffs.TryRemove(id, out var buff) && buff.BuffType != BuffType.None)
                    cleared.Add(buff);

            if (debuffIds.Count > 0)
            {
                session.RebuildSpecialStates(gameDataService);
                session.RecalculateStatsWithBuffs(gameDataService);
            }

            return (Any: debuffIds.Count > 0, Cleared: cleared);
        });

        foreach (var buff in removed.Cleared)
        {
            await target.Client.SendPacket(
                MagicProcessPacketWriter.CreateDurationExpired((byte)buff.BuffType));

            var statusType = GetPartyStatusCode(buff.BuffType);
            if (statusType > 0)
                await combatNotificationService.SendPartyStatusUpdateAsync(target, statusType, applied: false);
        }

        return removed.Any;
    }

    private static byte GetPartyStatusCode(BuffType buffType) => (byte)(buffType switch
    {
        BuffType.Blind or BuffType.DisableTargeting or BuffType.Unsight => PartyStatusIcon.Blind,
        _ => PartyStatusIcon.None,
    });

    private async Task ExecuteTransformAsync(
        UserSession caster, MagicData magic, int skillId, int targetId, MagicCharge charge)
    {
        if (!MagicTypeLookup.TryResolve(gameDataService.MagicType6Table, magic, skillId, out var type6Data))
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        var target = (SkillMoral)magic.Moral == SkillMoral.Self
            ? caster
            : sessionManager.GetByCharacterId(targetId);

        var use = (TransformationUse)type6Data.UserSkillUse;
        if (target == null
            || use == TransformationUse.GuardTower
            || (use == TransformationUse.MovingTower && caster.ZoneId != ZoneDelos)
            || !IsTransformationClassAllowed(caster.Class, type6Data.Class)
            || (type6Data.Nation != (byte)EntityNation.All && (byte)target.Nation != type6Data.Nation))
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        if (target.IsTransformed)
        {
            logger.LogWarning(
                "Transformation {SkillId} refused for {Name}: already transformed as {TransformId}",
                skillId, caster.Name, target.TransformId);
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        if (!await charge.TryPayAsync()
            || (type6Data.SkillSuccessRate > 0 && type6Data.SkillSuccessRate < PercentRoll
                && Random.Shared.Next(PercentRoll) >= type6Data.SkillSuccessRate))
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        var transformed = target.WithLock(recipient =>
        {
            if (recipient.IsTransformed)
                return false;

            recipient.TransformId = type6Data.TransformId;
            recipient.ActiveBuffs[skillId] = new ActiveBuff
            {
                MagicId = skillId,
                CasterId = caster.CharacterId,
                Duration = type6Data.Duration,
                ExpireTicks = DateTime.UtcNow.AddSeconds(type6Data.Duration).Ticks
            };
            return true;
        });

        if (!transformed)
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        var statePkt = MovementPacketWriter.Transformation(
            target.CharacterId, (byte)StateChangeType.Transformation, skillId);
        worldEvents.Share(target, statePkt);
        worldEvents.Magic(
            target, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, target.CharacterId,
            [0, 1, 0, type6Data.Duration], changesState: true);
    }

    private const byte ZoneDelos = (byte)ZoneId.Delos;

    private const byte ZoneForgottenTemple = (byte)ZoneId.ForgottenTemple;
    private const byte ZoneDungeonDefence = (byte)ZoneId.DungeonDefence;

    private async Task ExecuteStealthAsync(
        UserSession caster, MagicData magic, int skillId, int targetId, int[] data, MagicCharge charge)
    {
        if (!MagicTypeLookup.TryResolve(gameDataService.MagicType9Table, magic, skillId, out var type9Data))
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        var target = (SkillMoral)magic.Moral == SkillMoral.Self
            ? caster
            : sessionManager.GetByCharacterId(targetId);

        var stealthType = (MagicStealthType)type9Data.StateChange;
        var applied = target != null && stealthType switch
        {
            MagicStealthType.DispelOnMove or MagicStealthType.DispelOnAttack =>
                await HideAsync(caster, target, stealthType, skillId, type9Data, charge),
            MagicStealthType.SeeInvisible or MagicStealthType.SeeInvisibleParty =>
                await GrantSightAsync(caster, stealthType, skillId, type9Data, data, charge),
            MagicStealthType.GuardSummon => await SummonGuardAsync(caster, skillId, type9Data, data, charge),
            MagicStealthType.PetSummon => await CallPetAsync(caster, skillId, data, charge),
            _ => UnhandledStealth(caster, stealthType, skillId),
        };

        if (!applied)
        {
            await SendMagicFailAsync(caster, skillId);
            return;
        }

        if (stealthType is MagicStealthType.DispelOnMove or MagicStealthType.DispelOnAttack)
            await AnnounceStealthAsync(caster, target!, skillId, type9Data, data);
    }

    private async Task<bool> HideAsync(
        UserSession caster, UserSession target, MagicStealthType stealthType, int skillId,
        MagicType9Data type9Data, MagicCharge charge)
    {
        if (caster.ZoneId == ZoneForgottenTemple || caster.ZoneId == ZoneDungeonDefence)
            return false;

        if (target.StealthProhibited || target.IsInvisible || !await charge.TryPayAsync())
            return false;

        await stealthService.HideAsync(target, StealthRules.InvisibilityOf(gameDataService, skillId, stealthType));
        AddStealthBuff(target, caster, skillId, type9Data);
        return true;
    }

    private async Task<bool> GrantSightAsync(
        UserSession caster, MagicStealthType stealthType, int skillId, MagicType9Data type9Data,
        int[] data, MagicCharge charge)
    {
        var party = stealthType == MagicStealthType.SeeInvisibleParty && caster.IsInParty
            ? sessionManager.Parties.GetParty(caster.PartyIndex)
            : null;

        if (party == null)
        {
            if (HoldsStealthState(caster, stealthType) || !await charge.TryPayAsync())
                return false;

            await stealthService.GrantSightAsync(caster, type9Data.Radius);
            AddStealthBuff(caster, caster, skillId, type9Data);
            await AnnounceStealthAsync(caster, caster, skillId, type9Data, data);
            return true;
        }

        var members = party.MemberIds
            .Where(memberId => memberId >= 0)
            .Select(memberId => sessionManager.GetByCharacterId(memberId))
            .Where(member => member != null
                && member.ZoneId == caster.ZoneId
                && !HoldsStealthState(member, stealthType))
            .Select(member => member!)
            .ToList();

        if (members.Count == 0 || !await charge.TryPayAsync())
            return false;

        foreach (var member in members)
        {
            await stealthService.GrantSightAsync(member, type9Data.Radius);
            AddStealthBuff(member, caster, skillId, type9Data);
            await AnnounceStealthAsync(caster, member, skillId, type9Data, data);
        }

        return true;
    }

    private const int GuardCount = 1;

    private async Task<bool> SummonGuardAsync(
        UserSession caster, int skillId, MagicType9Data type9Data, int[] data, MagicCharge charge)
    {
        if (type9Data.MonsterNum <= 0 || !await charge.TryPayAsync())
            return false;

        await DismissGuardAsync(caster);
        var guards = await npcSummonService.SummonAsync(
            type9Data.MonsterNum, caster.ZoneId, caster.Room, (int)caster.X, (int)caster.Z, GuardCount, caster.Y,
            configure: guard =>
            {
                guard.NpcType = NpcData.TypeGuardSummon;
                guard.Nation = (EntityNation)caster.Nation;
                guard.OwnerCharId = caster.CharacterId;
                guard.IsAggressive = false;
            });
        if (guards.Count == 0)
            return false;

        caster.SummonedGuard = guards[0];

        AddStealthBuff(caster, caster, skillId, type9Data);
        await AnnounceStealthAsync(caster, caster, skillId, type9Data, data);
        return true;
    }

    private async Task<bool> CallPetAsync(UserSession caster, int skillId, int[] data, MagicCharge charge)
    {
        if (skillId == PetService.FamiliarChannelingSkill)
        {
            logger.LogDebug("Familiar channeling from {Name} is not implemented", caster.Name);
            return false;
        }

        if (!await petService.SummonAsync(caster) || caster.Pet?.Npc is not { } pet)
            return false;

        if (!await charge.TryPayAsync())
        {
            await petService.DismissAsync(caster);
            return false;
        }

        await caster.Client.SendPacket(MagicProcessPacketWriter.Create(
            MagicProcessOpcode.Effecting,
            skillId,
            (short)caster.CharacterId,
            (short)caster.CharacterId,
            [data[0], SkillSucceeded, data[2], PetEffectNoDuration, pet.UniqueId, data[5], data[6]]));
        return true;
    }

    private bool SummonsPet(int skillId) =>
        gameDataService.GetMagic(skillId) is { } magic
        && MagicTypeLookup.TryResolve(gameDataService.MagicType9Table, magic, skillId, out var type9)
        && (MagicStealthType)type9.StateChange == MagicStealthType.PetSummon;

    public async Task DismissGuardAsync(UserSession session)
    {
        if (session.SummonedGuard is not { } guard)
            return;

        session.SummonedGuard = null;
        await npcLifecycleService.DespawnAsync(guard);
    }

    private bool UnhandledStealth(UserSession caster, MagicStealthType stealthType, int skillId)
    {
        logger.LogDebug(
            "Unhandled stealth state {StealthType} on skill {SkillId} cast by {Name}",
            stealthType, skillId, caster.Name);
        return false;
    }

    private static void AddStealthBuff(
        UserSession target, UserSession caster, int skillId, MagicType9Data type9Data)
    {
        if (type9Data.Duration <= 0)
            return;

        target.ActiveBuffs[skillId] = new ActiveBuff
        {
            MagicId = skillId,
            CasterId = caster.CharacterId,
            Duration = type9Data.Duration,
            ExpireTicks = DateTime.UtcNow.AddSeconds(type9Data.Duration).Ticks
        };
    }

    private bool HoldsStealthState(UserSession session, MagicStealthType stealthType) =>
        session.ActiveBuffs.Keys.Any(activeId =>
            gameDataService.GetMagic(activeId) is { PrimaryType: MagicSkillType.Stealth } active
            && MagicTypeLookup.TryResolve(gameDataService.MagicType9Table, active, activeId, out var active9)
            && (MagicStealthType)active9.StateChange == stealthType);

    private Task AnnounceStealthAsync(
        UserSession caster, UserSession target, int skillId, MagicType9Data type9Data, int[] data)
    {
        worldEvents.Magic(
            caster,
            MagicProcessOpcode.Effecting,
            skillId,
            caster.CharacterId,
            target.CharacterId,
            [data[0], SkillSucceeded, data[2], type9Data.Duration, data[4], data[5], data[6]],
            changesState: true);
        return Task.CompletedTask;
    }

    private static Task SendMagicFailAsync(UserSession session, int skillId) =>
        session.Client.SendPacket(MagicProcessPacketWriter.CreateFail(skillId, session.CharacterId));
}
