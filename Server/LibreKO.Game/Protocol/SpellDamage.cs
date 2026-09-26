using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

internal static class SpellDamage
{
    private const int WholePercent = 100;
    private const int ArmourPenetration = 2;
    private const int ArmourSoftening = 240;
    private const float RandomDamageShare = 0.3f;
    private const int ResistSoftening = 200;
    private const int HighestResistCut = 40;

    public static int Against(
        UserSession caster, UserSession target, short hit, MagicAttribute element, bool withGear, IGameDataService gameData)
    {
        if (target.BlockMagic)
            return 0;

        var damage = Roll(caster, target.Stats.TotalAc, MagicDefender.Of(target, element).Resistance, hit, isPlayerTarget: true)
            + GearBonus(caster, element, withGear, gameData);
        if (target.MagicDamageReduction < WholePercent)
            damage = damage * target.MagicDamageReduction / WholePercent;

        return Math.Clamp(damage, 0, CombatUtils.MaxDamage);
    }

    public static int Against(
        UserSession caster, NpcInstance target, short hit, MagicAttribute element, bool withGear, IGameDataService gameData) =>
        Math.Clamp(
            Roll(caster, target.EffectiveAc, MagicDefender.Of(target, element).Resistance, hit, isPlayerTarget: false)
                + GearBonus(caster, element, withGear, gameData),
            0,
            CombatUtils.MaxDamage);

    public static int ResistCut(int resistance)
    {
        var resist = Math.Max(0, resistance);
        return Math.Min(HighestResistCut, resist * WholePercent / (resist + ResistSoftening));
    }

    public static async Task<int> HurtAsync(
        UserSession caster, UserSession target, int amount, ICombatLifecycleService combat, long nowTicks)
    {
        var outcome = target.ApplyDamage(GmMode.Taken(target, GmMode.Dealt(caster, target.Hp, amount)));
        if (outcome.Dealt > 0)
        {
            target.CombatActions.LastHitTicks = nowTicks;
            await combat.SendHpChangeAsync(target, caster.CharacterId);
            await combat.SendPlayerTargetHpAsync(caster, target, outcome.Dealt);
        }

        if (outcome.Killed)
            await combat.HandlePlayerDeathAsync(target, caster);

        return outcome.Dealt;
    }

    public static async Task<int> HurtAsync(
        UserSession caster, NpcInstance target, int amount, ICombatLifecycleService combat, SessionManager sessions)
    {
        combat.SetNpcAggro(target, caster);
        var outcome = target.ApplyDamage(GmMode.Dealt(caster, target.Hp, amount));
        if (outcome.Dealt > 0)
        {
            target.RecordDamage(caster.CharacterId, outcome.Dealt, caster, id => sessions.GetByCharacterId(id));
            await combat.SendNpcTargetHpAsync(caster, target, outcome.Dealt);
        }

        if (outcome.Killed)
            await combat.HandleNpcDeathAsync(target, caster);

        return outcome.Dealt;
    }

    private static int Roll(UserSession caster, int armour, int resistance, short hit, bool isPlayerTarget)
    {
        var hitBase = MagicCombatHelper.GetSkillAttackPower(caster, isPlayerTarget) * ArmourPenetration
            / (Math.Max(0, armour) + ArmourSoftening);
        var damage = hitBase * hit / WholePercent;
        damage += (int)(RandomDamageShare * Random.Shared.Next(0, Math.Max(1, damage)));
        return damage * (WholePercent - ResistCut(resistance)) / WholePercent;
    }

    private static int GearBonus(UserSession caster, MagicAttribute element, bool withGear, IGameDataService gameData) =>
        withGear ? MagicCombatHelper.ElementalGearBonus(caster, element, gameData) : 0;
}
