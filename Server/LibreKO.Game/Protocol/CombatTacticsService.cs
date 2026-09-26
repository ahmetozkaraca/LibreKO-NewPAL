using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public readonly record struct OpeningResult(short Hit, byte Conditions)
{
    public static readonly OpeningResult None = new(0, 0);
}

public interface ICombatTactics
{
    OpeningResult ClaimOpening(UserSession caster, int skillId, UserSession target);
    OpeningResult ClaimOpening(UserSession caster, int skillId, NpcInstance target);
    Task ReportOpeningAsync(UserSession caster, int targetId, OpeningResult opening);
    Task<bool> TryAvoidAsync(UserSession defender);
    Task NoteDodgeAsync(UserSession defender);
    void LeaveStealth(UserSession session);
    bool Misses(UserSession attacker);
    bool Misses(NpcInstance attacker);
    Task LeechAsync(UserSession attacker, int dealt, int? skillId = null);
    Task<bool> TryMoveAsync(UserSession caster, int skillId, int targetId, int[] data, MagicCharge charge);
    Task<bool> ClearMovementCursesAsync(UserSession session);
    bool RidesOnHit(int skillId);
}

public sealed class CombatTacticsService(
    SessionManager sessionManager,
    IGameDataService gameData,
    IContentCatalogSource catalogSource,
    ICrowdControlService crowdControl,
    IStealthService stealthService,
    IWorldMovementService worldMovementService,
    IMagicTimingService magicTiming,
    ICombatLifecycleService combatLifecycle,
    IUserNotificationService userNotification,
    WorldEventFanout worldEvents,
    IOptions<GameServerSettings> settings,
    TimeProvider time) : ICombatTactics
{
    private const float LeapStep = 0.5f;
    private const float Nearby = 0.01f;
    private const float HeadingScale = 100f;
    private const float StraightAngle = 180f;
    private const int SkillSucceeded = 1;

    private OpeningSettings Openings => settings.Value.PlayStyles.Openings;

    public OpeningResult ClaimOpening(UserSession caster, int skillId, UserSession target) =>
        Claim(caster, skillId, () => IsBehind(caster, target), () => IsControlled(target));

    public OpeningResult ClaimOpening(UserSession caster, int skillId, NpcInstance target) =>
        Claim(caster, skillId, () => IsBehind(caster, target), () => target.Ailments.IsControlled(Now()));

    public Task ReportOpeningAsync(UserSession caster, int targetId, OpeningResult opening) =>
        opening.Conditions == 0
            ? Task.CompletedTask
            : caster.Client.SendPacket(PlayStylePacketWriter.Opening(targetId, opening.Conditions));

    public async Task<bool> TryAvoidAsync(UserSession defender)
    {
        if (Now() < defender.Openings.TumbleUntilTicks)
        {
            await GrantRiposteAsync(defender);
            return true;
        }

        if (HeldBuff(defender, buff => buff.Parry) is not { } parry)
            return false;

        var removed = defender.WithLock(session =>
        {
            if (!session.ActiveBuffs.TryRemove(parry.SkillId, out var held))
                return null;

            session.RecalculateStatsWithBuffs(gameData);
            return held;
        });
        if (removed == null)
            return false;

        await defender.Client.SendPacket(MagicProcessPacketWriter.CreateDurationExpired((byte)removed.BuffType));
        await userNotification.SendStatUpdateAsync(defender);
        await GrantRiposteAsync(defender);
        await ResetChainAsync(defender, parry.Buff.Resets);
        return true;
    }

    public async Task NoteDodgeAsync(UserSession defender)
    {
        if (HeldBuff(defender, buff => buff.Riposte) is not { } evade)
            return;

        await GrantRiposteAsync(defender);
        await ResetChainAsync(defender, evade.Buff.Resets);
    }

    public void LeaveStealth(UserSession session)
    {
        if (session.IsInvisible)
            NoteAmbush(session);
    }

    private void NoteAmbush(UserSession session)
    {
        var until = Now() + TimeSpan.FromSeconds(Openings.AmbushSeconds).Ticks;
        session.WithLock(s => s.Openings.AmbushUntilTicks = until);
    }

    public bool Misses(UserSession attacker) => Rolls(attacker.MissChance);

    public bool Misses(NpcInstance attacker) => Rolls(attacker.Ailments.MissChance);

    public async Task LeechAsync(UserSession attacker, int dealt, int? skillId = null)
    {
        if (dealt <= 0)
            return;

        var percent = (HeldBuff(attacker, buff => buff.Lifesteal > 0)?.Buff.Lifesteal ?? 0)
            + (skillId is { } id ? catalogSource.Current?.Skills.GetValueOrDefault(id)?.Strike?.Lifesteal ?? 0 : 0);
        var drained = dealt * percent / CombatOpenings.WholePercent;
        if (drained > 0 && attacker.Heal(drained) > 0)
            await combatLifecycle.SendHpChangeAsync(attacker);
    }

    public async Task<bool> TryMoveAsync(UserSession caster, int skillId, int targetId, int[] data, MagicCharge charge)
    {
        if (catalogSource.Current?.Skills.GetValueOrDefault(skillId) is not { } skill)
            return false;

        if (skill.Steps)
        {
            await StepAsync(caster, skillId, targetId, data, charge);
            return true;
        }

        if (skill.Leap is { } leap)
        {
            await LeapAsync(caster, skillId, leap, data, charge);
            return true;
        }

        return false;
    }

    public bool RidesOnHit(int skillId) =>
        catalogSource.Current?.Skills.GetValueOrDefault(skillId) is { Strike: not null, Curse: not null };

    public async Task<bool> ClearMovementCursesAsync(UserSession session)
    {
        var cleared = session.WithLock(s =>
        {
            var held = s.ActiveBuffs
                .Where(entry => entry.Value.CasterId != s.CharacterId && HoldsBack(entry.Value))
                .Select(entry => entry.Key)
                .ToList();
            var removed = new List<BuffType>();
            foreach (var skillId in held)
            {
                if (s.ActiveBuffs.TryRemove(skillId, out var buff))
                    removed.Add(buff.BuffType);
            }

            if (removed.Count > 0)
                s.RecalculateStatsWithBuffs(gameData);
            return removed;
        });

        foreach (var buffType in cleared.Distinct())
            await session.Client.SendPacket(MagicProcessPacketWriter.CreateDurationExpired((byte)buffType));
        if (cleared.Count > 0)
            await userNotification.SendStatUpdateAsync(session);
        return cleared.Count > 0;
    }

    private OpeningResult Claim(UserSession caster, int skillId, Func<bool> behind, Func<bool> controlled)
    {
        if (catalogSource.Current?.Skills.GetValueOrDefault(skillId) is not { Finisher: true })
            return OpeningResult.None;

        var now = Now();
        var exposes = HeldBuff(caster, buff => buff.Exposes) != null;
        var (ambush, riposte) = caster.WithLock(session =>
        {
            var claimed = (now < session.Openings.AmbushUntilTicks, now < session.Openings.RiposteUntilTicks);
            session.Openings.AmbushUntilTicks = 0;
            session.Openings.RiposteUntilTicks = 0;
            return claimed;
        });

        var conditions = Count(behind()) + Count(exposes || controlled()) + Count(ambush) + Count(riposte);
        var counted = (byte)Math.Min(conditions, Openings.MaxConditions);
        return new OpeningResult((short)(counted * Openings.HitPerCondition), counted);
    }

    private static int Count(bool condition) => condition ? 1 : 0;

    private bool IsBehind(UserSession caster, UserSession target)
    {
        var heading = target.Direction / HeadingScale;
        return IsBehind(caster, target.X, target.Z, MathF.Sin(heading), MathF.Cos(heading));
    }

    private bool IsBehind(UserSession caster, NpcInstance target)
    {
        if (target.TargetUserId == caster.CharacterId)
            return false;

        if (target.TargetUserId != 0 && sessionManager.GetByCharacterId(target.TargetUserId) is { } engaged)
            return IsBehind(caster, target.X, target.Z, engaged.X - target.X, engaged.Z - target.Z);

        return !target.IsMoving
            || IsBehind(caster, target.X, target.Z, target.TargetX - target.X, target.TargetZ - target.Z);
    }

    private bool IsBehind(UserSession caster, float targetX, float targetZ, float facingX, float facingZ)
    {
        var towardX = caster.X - targetX;
        var towardZ = caster.Z - targetZ;
        var towardLength = MathF.Sqrt(towardX * towardX + towardZ * towardZ);
        var facingLength = MathF.Sqrt(facingX * facingX + facingZ * facingZ);
        if (towardLength < Nearby || facingLength < Nearby)
            return false;

        var cosine = (towardX * facingX + towardZ * facingZ) / (towardLength * facingLength);
        var limit = MathF.Cos((StraightAngle - Openings.BehindArcDegrees / 2f) * MathF.PI / StraightAngle);
        return cosine <= limit;
    }

    private static bool IsControlled(UserSession target) =>
        target.ActiveBuffs.Values.Any(buff =>
            !buff.IsExpired && buff.CasterId != target.CharacterId && Controls(buff));

    private static bool Controls(ActiveBuff buff) => buff.BuffType switch
    {
        BuffType.Speed => buff.BonusSpeed < CombatOpenings.WholePercent,
        BuffType.Freeze or BuffType.Speed2 or BuffType.Stun or BuffType.Sleep or BuffType.SilenceTarget
            or BuffType.ProhibitInvis or BuffType.Blind or BuffType.DisableTargeting or BuffType.Unsight => true,
        _ => false,
    };

    private static bool HoldsBack(ActiveBuff buff) => buff.BuffType switch
    {
        BuffType.Speed => buff.BonusSpeed < CombatOpenings.WholePercent,
        BuffType.Freeze or BuffType.Speed2 => true,
        _ => false,
    };

    private async Task GrantRiposteAsync(UserSession defender)
    {
        var until = Now() + TimeSpan.FromSeconds(Openings.RiposteSeconds).Ticks;
        defender.WithLock(session => session.Openings.RiposteUntilTicks = until);
        await defender.Client.SendPacket(PlayStylePacketWriter.Riposte((byte)Openings.RiposteSeconds));
    }

    private async Task ResetChainAsync(UserSession defender, string? chain)
    {
        if (chain == null || catalogSource.Current is not { } catalog
            || catalog.Skills.Values.FirstOrDefault(skill => skill.Chain == chain) is not { } rank)
            return;

        magicTiming.RefundCooldown(defender, rank.Id);
        await defender.Client.SendPacket(PlayStylePacketWriter.CooldownReset(catalog.CooldownKeyOf(rank.Id)));
    }

    private (int SkillId, CatalogBuff Buff)? HeldBuff(UserSession session, Func<CatalogBuff, bool> kind)
    {
        if (catalogSource.Current is not { } catalog)
            return null;

        foreach (var (skillId, buff) in session.ActiveBuffs)
        {
            if (!buff.IsExpired && catalog.Skills.GetValueOrDefault(skillId)?.Buff is { } tuned && kind(tuned))
                return (skillId, tuned);
        }

        return null;
    }

    private async Task StepAsync(UserSession caster, int skillId, int targetId, int[] data, MagicCharge charge)
    {
        var destination = StepTarget(caster, targetId);
        if (destination is not { } spot
            || !crowdControl.CanDash(caster, skillId, spot.X, spot.Z)
            || !await charge.TryPayAsync())
        {
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
            return;
        }

        await crowdControl.DashAsync(caster, skillId, spot.X, spot.Z);
        NoteAmbush(caster);
        worldEvents.Magic(caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, targetId, data);
    }

    private (float X, float Z)? StepTarget(UserSession caster, int targetId)
    {
        if (sessionManager.GetByCharacterId(targetId) is { } player)
        {
            return player.Hp > 0 && PvpRules.CanAttackPlayer(caster, player) && stealthService.CanTarget(caster, player)
                ? (player.X, player.Z)
                : null;
        }

        return sessionManager.Regions.GetNpc(targetId) is { IsAlive: true } npc
            && npc.ZoneId == caster.ZoneId
            && NpcHostility.IsAttackableBy(npc, caster)
                ? (npc.X, npc.Z)
                : null;
    }

    private async Task LeapAsync(UserSession caster, int skillId, short leap, int[] data, MagicCharge charge)
    {
        if (!caster.CanTeleport || !await charge.TryPayAsync())
        {
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
            return;
        }

        var heading = caster.Direction / HeadingScale;
        var backX = -MathF.Sin(heading);
        var backZ = -MathF.Cos(heading);
        var landX = caster.X;
        var landZ = caster.Z;
        for (var travelled = LeapStep; travelled <= leap; travelled += LeapStep)
        {
            var x = caster.X + backX * travelled;
            var z = caster.Z + backZ * travelled;
            if (sessionManager.Maps is { } maps
                && (!maps.IsValidPosition(caster.ZoneId, x, z) || !maps.IsMovable(caster.ZoneId, x, z)))
                break;

            landX = x;
            landZ = z;
        }

        var until = Now() + TimeSpan.FromSeconds(Openings.TumbleSeconds).Ticks;
        caster.WithLock(session => session.Openings.TumbleUntilTicks = until);
        await ClearMovementCursesAsync(caster);
        if (landX != caster.X || landZ != caster.Z)
        {
            await worldMovementService.WarpAsync(
                caster,
                (ushort)(landX * WorldMovementService.PositionScale),
                (ushort)(landZ * WorldMovementService.PositionScale));
        }

        worldEvents.Magic(
            caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, caster.CharacterId,
            [data[0], SkillSucceeded, data[2], Openings.TumbleSeconds, data[4], data[5], data[6]]);
    }

    private static bool Rolls(int chance) => chance > 0 && Random.Shared.Next(CombatOpenings.WholePercent) < chance;

    private long Now() => time.GetUtcNow().UtcTicks;
}
