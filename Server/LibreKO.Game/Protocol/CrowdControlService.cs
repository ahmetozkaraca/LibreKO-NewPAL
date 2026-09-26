using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public interface ICrowdControlService
{
    bool IsImmune(UserSession caster, UserSession target, MagicType4Data row);
    short DurationAgainst(int skillId, short duration, UserSession target);
    void GrantImmunity(UserSession caster, UserSession target, MagicType4Data row, short duration);
    bool CanDash(UserSession caster, int skillId, float targetX, float targetZ);
    Task DashAsync(UserSession caster, int skillId, float targetX, float targetZ);
    Task<bool> TryCurseNpcAsync(UserSession caster, int skillId, int targetId, MagicType4Data row, int[] data, MagicCharge charge);
    Task<bool> CurseNpcAsync(UserSession caster, int skillId, NpcInstance npc, MagicType4Data row, int[] data);
}

public sealed class CrowdControlService(
    SessionManager sessionManager,
    ICombatLifecycleService combatLifecycleService,
    IWorldMovementService worldMovementService,
    IContentCatalogSource catalogSource,
    IOptions<GameServerSettings> settings,
    WorldEventFanout worldEvents,
    TimeProvider time) : ICrowdControlService
{
    private const short NeutralPercent = 100;
    private const short ShortestEffectSeconds = 1;
    private const int SkillSucceeded = 1;
    private const ushort Standing = 0;
    private const short StoppedSpeed = 0;
    private const float DashStopShort = 1.5f;
    private const float PositionScale = 10f;

    public bool IsImmune(UserSession caster, UserSession target, MagicType4Data row) =>
        GroupOf(row) is { } group
        && caster.CharacterId != target.CharacterId
        && target.CrowdControlImmuneUntil.TryGetValue(group, out var until)
        && Now() < until;

    public short DurationAgainst(int skillId, short duration, UserSession target) =>
        Scaled(skillId, duration, resist => resist switch
        {
            CatalogResist.Cold => target.Stats.ColdR,
            CatalogResist.Lightning => target.Stats.LightningR,
            CatalogResist.Magic => target.Stats.MagicR,
            _ => 0,
        });

    public void GrantImmunity(UserSession caster, UserSession target, MagicType4Data row, short duration)
    {
        var immunity = settings.Value.PlayStyles.CrowdControlImmunitySeconds;
        if (immunity <= 0 || caster.CharacterId == target.CharacterId || GroupOf(row) is not { } group)
            return;

        target.CrowdControlImmuneUntil[group] = Now() + TimeSpan.FromSeconds(duration + immunity).Ticks;
    }

    public async Task<bool> TryCurseNpcAsync(
        UserSession caster, int skillId, int targetId, MagicType4Data row, int[] data, MagicCharge charge)
    {
        if (!CursesNpcs(skillId) || sessionManager.Regions.GetNpc(targetId) is not { } npc)
            return false;

        if (!npc.IsAlive || npc.ZoneId != caster.ZoneId || !NpcHostility.IsAttackableBy(npc, caster)
            || !CanDash(caster, skillId, npc.X, npc.Z)
            || !await charge.TryPayAsync())
        {
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);
            return true;
        }

        await DashAsync(caster, skillId, npc.X, npc.Z);
        return await CurseNpcAsync(caster, skillId, npc, row, data);
    }

    public async Task<bool> CurseNpcAsync(UserSession caster, int skillId, NpcInstance npc, MagicType4Data row, int[] data)
    {
        if (!CursesNpcs(skillId))
            return false;

        var duration = Scaled(skillId, row.Duration, resist => resist switch
        {
            CatalogResist.Cold => npc.ColdR,
            CatalogResist.Lightning => npc.LightningR,
            CatalogResist.Magic => npc.MagicR,
            _ => 0,
        });
        var until = Now() + TimeSpan.FromSeconds(duration).Ticks;
        var halted = npc.WithLock(target =>
        {
            switch ((BuffType)row.BuffType)
            {
                case BuffType.Speed:
                    target.Ailments.Slow(row.Speed, until);
                    break;
                case BuffType.Stun:
                    target.Ailments.Stun(until);
                    target.IsMoving = false;
                    return true;
                case BuffType.SilenceTarget:
                    target.Ailments.Silence(until);
                    break;
                case BuffType.ReduceTarget:
                    target.Ailments.BreakArmor(row.AcPct, until);
                    break;
                case BuffType.Damage:
                    target.Ailments.Weaken(row.Attack, until);
                    break;
                case BuffType.AttackSpeed:
                    target.Ailments.Cripple(row.AttackSpeed, until);
                    break;
                case BuffType.Freeze when row.Speed == StoppedSpeed:
                    target.Ailments.Root(until);
                    target.IsMoving = false;
                    return true;
                case BuffType.Freeze:
                    target.Ailments.Slow(row.Speed, until);
                    break;
                case BuffType.ProhibitInvis:
                    target.Ailments.Mark(row.SpecialAmount, until);
                    break;
                case BuffType.Blind:
                    target.Ailments.Blind(row.SpecialAmount, until);
                    break;
                case BuffType.Sunder:
                    target.Ailments.BreakArmor(row.AcPct, until);
                    break;
                case BuffType.Hex:
                    target.Ailments.Hex(-row.MagicR, until);
                    break;
                case BuffType.Frailty:
                    target.Ailments.Frail(row.SpecialAmount, until);
                    break;
            }

            return false;
        });

        combatLifecycleService.SetNpcAggro(npc, caster);
        if (halted)
        {
            await sessionManager.Regions.BroadcastFromNpc(
                npc, NpcSpawnPacketWriter.Move(npc.UniqueId, npc.GetPosX, npc.GetPosZ, npc.GetPosY, Standing));
        }

        worldEvents.Magic(
            caster,
            MagicProcessOpcode.Effecting,
            skillId,
            caster.CharacterId,
            npc.UniqueId,
            [data[0], SkillSucceeded, data[2], duration, data[4], row.Speed, data[6]]);
        return true;
    }

    private bool CursesNpcs(int skillId) => catalogSource.Current?.Skills.GetValueOrDefault(skillId)?.Curse != null;

    public bool CanDash(UserSession caster, int skillId, float targetX, float targetZ) =>
        DashOf(skillId) is not { } reach
        || (caster.CanTeleport && Distance(caster, targetX, targetZ) <= reach + Reach.LatencyAllowance);

    public async Task DashAsync(UserSession caster, int skillId, float targetX, float targetZ)
    {
        var distance = Distance(caster, targetX, targetZ);
        if (DashOf(skillId) == null || distance <= DashStopShort)
            return;

        var travelled = (distance - DashStopShort) / distance;
        var x = caster.X + (targetX - caster.X) * travelled;
        var z = caster.Z + (targetZ - caster.Z) * travelled;
        await worldMovementService.WarpAsync(caster, (ushort)(x * PositionScale), (ushort)(z * PositionScale));
    }

    private short? DashOf(int skillId) => catalogSource.Current?.Skills.GetValueOrDefault(skillId)?.Dash;

    private static float Distance(UserSession caster, float x, float z) =>
        MathF.Sqrt((caster.X - x) * (caster.X - x) + (caster.Z - z) * (caster.Z - z));

    private short Scaled(int skillId, short duration, Func<CatalogResist, int> resistOf)
    {
        if (catalogSource.Current?.Skills.GetValueOrDefault(skillId)?.Curse is not { } curse)
            return duration;

        var halving = settings.Value.PlayStyles.ResistHalvingPoint;
        var resist = Math.Max(0, resistOf(curse.Resist));
        return (short)Math.Max(ShortestEffectSeconds, duration * halving / (halving + resist));
    }

    private static BuffType? GroupOf(MagicType4Data row) => (BuffType)row.BuffType switch
    {
        BuffType.Speed when row.Speed < NeutralPercent => BuffType.Speed,
        BuffType.Freeze when row.Speed == StoppedSpeed => BuffType.Freeze,
        BuffType.Speed2 or BuffType.Freeze => BuffType.Speed,
        BuffType.Stun or BuffType.Sleep => BuffType.Stun,
        BuffType.SilenceTarget => BuffType.SilenceTarget,
        _ => null,
    };

    private long Now() => time.GetUtcNow().UtcTicks;
}
