using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public interface ISpellService
{
    Task<bool> TryCastAsync(UserSession caster, int skillId, int targetId, int[] data, MagicCharge charge);
}

public sealed class SpellService(
    SessionManager sessionManager,
    IGameDataService gameData,
    IContentCatalogSource catalogSource,
    ICombatLifecycleService combatLifecycle,
    ICombatTactics tactics,
    IStealthService stealthService,
    ISpellFields fields,
    IOptions<GameServerSettings> settings,
    WorldEventFanout worldEvents,
    TimeProvider time) : ISpellService
{
    private const int CentreXSlot = 0;
    private const int SucceededSlot = 1;
    private const int CentreZSlot = 2;
    private const int OutcomeSlot = 3;
    private const int SkillSucceeded = 1;
    private const int Missed = -100;
    private const int Struck = 0;

    private static readonly long TicksPerTenth = TimeSpan.TicksPerSecond / 10;

    public async Task<bool> TryCastAsync(UserSession caster, int skillId, int targetId, int[] data, MagicCharge charge)
    {
        if (catalogSource.Current?.Skills.GetValueOrDefault(skillId) is not { Casts: true } skill)
            return false;

        var cast = skill.Spell is { } spell
            ? await StrikeAsync(caster, skillId, spell, targetId, data, charge)
            : await OpenFieldAsync(caster, skillId, skill.Field!, data, charge);
        if (!cast)
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);

        return true;
    }

    private async Task<bool> StrikeAsync(
        UserSession caster, int skillId, CatalogSpell spell, int targetId, int[] data, MagicCharge charge)
    {
        var hit = settings.Value.PlayStyles.Spells.HitOf(spell);
        int dealt;
        if (sessionManager.GetByCharacterId(targetId) is { } player)
        {
            if (player.Hp <= 0 || player.ZoneId != caster.ZoneId
                || !PvpRules.CanAttackPlayer(caster, player) || !stealthService.CanTarget(caster, player)
                || !await charge.TryPayAsync())
                return false;

            await RevealAsync(caster);
            dealt = tactics.Misses(caster)
                ? 0
                : await SpellDamage.HurtAsync(
                    caster, player, SpellDamage.Against(caster, player, hit, spell.Element, withGear: true, gameData),
                    combatLifecycle, time.GetUtcNow().UtcTicks);
        }
        else
        {
            var npc = sessionManager.Regions.GetNpc(targetId);
            if (npc is not { IsAlive: true } || npc.ZoneId != caster.ZoneId || !NpcHostility.IsAttackableBy(npc, caster)
                || !await charge.TryPayAsync())
                return false;

            await RevealAsync(caster);
            dealt = tactics.Misses(caster)
                ? 0
                : await SpellDamage.HurtAsync(
                    caster, npc, SpellDamage.Against(caster, npc, hit, spell.Element, withGear: true, gameData),
                    combatLifecycle, sessionManager);
        }

        data[OutcomeSlot] = dealt > 0 ? Struck : Missed;
        worldEvents.Magic(caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, targetId, data);
        return true;
    }

    private async Task<bool> OpenFieldAsync(
        UserSession caster, int skillId, CatalogField field, int[] data, MagicCharge charge)
    {
        if ((!field.AroundCaster && !MagicAreaTargets.HasCentre(data)) || !await charge.TryPayAsync())
            return false;

        var landed = (int[])data.Clone();
        if (field.AroundCaster)
        {
            landed[CentreXSlot] = (int)caster.X;
            landed[CentreZSlot] = (int)caster.Z;
        }

        landed[SucceededSlot] = SkillSucceeded;
        landed[OutcomeSlot] = field.Duration;

        await RevealAsync(caster);
        var starts = time.GetUtcNow().UtcTicks + field.Delay * TicksPerTenth;
        fields.Open(new SpellField
        {
            CasterId = caster.CharacterId,
            SkillId = skillId,
            Room = caster.Room,
            ZoneId = caster.ZoneId,
            X = landed[CentreXSlot],
            Z = landed[CentreZSlot],
            Shape = field,
            StartTicks = starts,
            EndTicks = starts + TimeSpan.FromSeconds(field.Duration).Ticks,
        });

        worldEvents.AreaMagic(caster, skillId, [], landed);
        worldEvents.Share(caster, PlayStylePacketWriter.Field(
            caster.CharacterId, skillId, (short)landed[CentreXSlot], (short)landed[CentreZSlot], field.Radius, field.Delay,
            field.Duration, field.Burns));
        return true;
    }

    private async Task RevealAsync(UserSession caster)
    {
        tactics.LeaveStealth(caster);
        await stealthService.RevealAsync(caster, InvisibilityType.None);
    }
}
