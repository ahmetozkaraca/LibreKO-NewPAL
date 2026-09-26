using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

public interface IHealingService
{
    Task<bool> TryCastAsync(UserSession caster, int skillId, int targetId, int[] data, MagicCharge charge);
}

public sealed class HealingService(
    SessionManager sessionManager,
    IContentCatalogSource catalogSource,
    IBuffRules buffRules,
    IHealingGrounds grounds,
    IStealthService stealthService,
    WorldEventFanout worldEvents,
    TimeProvider time) : IHealingService
{
    private const int SucceededSlot = 1;
    private const int DurationSlot = 3;
    private const int CentreXSlot = 0;
    private const int CentreZSlot = 2;
    private const int SkillSucceeded = 1;

    private static readonly long TickTicks = TimeSpan.FromSeconds(Mending.TickSeconds).Ticks;

    public async Task<bool> TryCastAsync(UserSession caster, int skillId, int targetId, int[] data, MagicCharge charge)
    {
        if (catalogSource.Current?.Skills.GetValueOrDefault(skillId)?.Heal is not { } heal)
            return false;

        var landed = heal.Shape switch
        {
            CatalogHealShape.Ground => await OpenGroundAsync(caster, skillId, heal, data, charge),
            CatalogHealShape.Party => await MendPartyAsync(caster, skillId, heal, data, charge),
            _ => await MendOneAsync(caster, skillId, heal, targetId, data, charge),
        };
        if (!landed)
            await MagicCombatHelper.SendMagicFailAsync(caster, skillId);

        return true;
    }

    private async Task<bool> MendOneAsync(
        UserSession caster, int skillId, CatalogHeal heal, int targetId, int[] data, MagicCharge charge)
    {
        var target = targetId == caster.CharacterId ? caster : sessionManager.GetByCharacterId(targetId);
        if (target == null
            || (target != caster && !PvpRules.IsAlly(caster, target))
            || !CanMend(target, heal, HealSlot.Single)
            || !await charge.TryPayAsync())
            return false;

        await stealthService.RevealAsync(caster, InvisibilityType.None);
        if (!Mend(caster, target, skillId, heal, HealSlot.Single))
            return false;

        worldEvents.Magic(
            caster, MagicProcessOpcode.Effecting, skillId, caster.CharacterId, target.CharacterId, Landed(data, heal));
        return true;
    }

    private async Task<bool> MendPartyAsync(
        UserSession caster, int skillId, CatalogHeal heal, int[] data, MagicCharge charge)
    {
        var recipients = buffRules.PartyAround(caster, heal.Radius)
            .Where(member => CanMend(member, heal, HealSlot.Area))
            .ToList();
        if (recipients.Count == 0 || !await charge.TryPayAsync())
            return false;

        await stealthService.RevealAsync(caster, InvisibilityType.None);
        var mended = new HashSet<int>();
        foreach (var recipient in recipients)
        {
            if (Mend(caster, recipient, skillId, heal, HealSlot.Area))
                mended.Add(recipient.CharacterId);
        }

        if (mended.Count == 0)
            return false;

        worldEvents.AreaMagic(caster, skillId, mended, Landed(data, heal));
        return true;
    }

    private async Task<bool> OpenGroundAsync(
        UserSession caster, int skillId, CatalogHeal heal, int[] data, MagicCharge charge)
    {
        if (!MagicAreaTargets.HasCentre(data) || !await charge.TryPayAsync())
            return false;

        await stealthService.RevealAsync(caster, InvisibilityType.None);
        grounds.Open(new HealingGround
        {
            CasterId = caster.CharacterId,
            SkillId = skillId,
            ZoneId = caster.ZoneId,
            X = data[CentreXSlot],
            Z = data[CentreZSlot],
            Radius = heal.Radius,
            Percent = heal.Percent,
            Ticks = Mending.Ticks(heal.Duration),
            NextTickTicks = time.GetUtcNow().UtcTicks + TickTicks,
        });

        worldEvents.AreaMagic(caster, skillId, [], Landed(data, heal));
        worldEvents.Share(caster, PlayStylePacketWriter.Sanctuary(
            caster.CharacterId, skillId, (short)data[CentreXSlot], (short)data[CentreZSlot], heal.Radius, heal.Duration));
        return true;
    }

    private bool CanMend(UserSession target, CatalogHeal heal, HealSlot slot)
    {
        var now = time.GetUtcNow().UtcTicks;
        return target.WithLock(session => Accepts(session, heal, slot, now));
    }

    private bool Mend(UserSession caster, UserSession target, int skillId, CatalogHeal heal, HealSlot slot)
    {
        var now = time.GetUtcNow().UtcTicks;
        return target.WithLock(session =>
        {
            var ticks = Mending.Ticks(heal.Duration);
            var perTick = Mending.PerTick(session.MaxHp, heal.Percent, ticks);
            if (!Accepts(session, heal, slot, now) || perTick <= 0)
                return false;

            Mending.DropWeaker(session, slot);
            session.ActiveOverTimeEffects[skillId] = new ActiveOverTimeEffect
            {
                MagicId = skillId,
                CasterId = caster.CharacterId,
                TickAmount = (short)Math.Min(perTick, short.MaxValue),
                TickIntervalSeconds = Mending.TickSeconds,
                TickLimit = ticks,
                NextTickTicks = now + TickTicks,
                Slot = slot,
                Percent = heal.Percent,
            };
            return true;
        });
    }

    private bool Accepts(UserSession target, CatalogHeal heal, HealSlot slot, long now) =>
        target.Hp > 0
        && !Mending.HoldsStronger(target, slot, heal.Percent)
        && (slot != HealSlot.Area || !grounds.Covers(target.CharacterId, HealingGroundService.NoCaster, heal.Percent, now));

    private static int[] Landed(int[] data, CatalogHeal heal)
    {
        var landed = (int[])data.Clone();
        landed[SucceededSlot] = SkillSucceeded;
        landed[DurationSlot] = heal.Duration;
        return landed;
    }
}
