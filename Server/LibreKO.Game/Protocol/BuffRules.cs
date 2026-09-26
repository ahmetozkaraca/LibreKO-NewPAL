using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Configuration;
using LibreKO.Game.World;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public interface IBuffRules
{
    bool Blocks(UserSession target, int skillId, MagicType4Data row);
    IReadOnlyList<UserSession> Recipients(UserSession caster, UserSession target, MagicData magic, MagicType4Data row);
    IReadOnlyList<UserSession> PartyAround(UserSession caster, short radius);
}

public sealed class BuffRules(
    SessionManager sessionManager,
    IGameDataService gameData,
    IOptions<GameServerSettings> settings) : IBuffRules
{
    private const short NeutralPercent = 100;

    public bool Blocks(UserSession target, int skillId, MagicType4Data row)
    {
        var buffType = (BuffType)row.BuffType;
        if (buffType == BuffType.None)
            return false;

        var held = target.ActiveBuffs
            .Where(entry => entry.Value.BuffType == buffType && !entry.Value.IsExpired)
            .ToList();
        if (held.Count == 0)
            return false;

        if (!settings.Value.PlayStyles.Enabled)
            return true;

        return held.Any(entry =>
            entry.Key == skillId
            || gameData.MagicType4Table.GetValueOrDefault(entry.Key) is not { } existing
            || !MagicBuffClassifier.IsBuff(existing)
            || Strength(buffType, row) is not { } strength
            || Strength(buffType, existing) is not { } heldStrength
            || strength < heldStrength);
    }

    public IReadOnlyList<UserSession> Recipients(UserSession caster, UserSession target, MagicData magic, MagicType4Data row)
    {
        if (!settings.Value.PlayStyles.Enabled || (SkillMoral)magic.Moral != SkillMoral.PartyAll || row.Radius <= 0)
            return [target];

        return PartyAround(caster, row.Radius);
    }

    public IReadOnlyList<UserSession> PartyAround(UserSession caster, short radius)
    {
        var reachSq = (float)radius * radius;
        List<UserSession> recipients = [caster];
        if (!caster.IsInParty || sessionManager.Parties.GetParty(caster.PartyIndex) is not { } party)
            return recipients;

        foreach (var memberId in party.MemberIds)
        {
            if (memberId == PartyGroup.NoMember || memberId == caster.CharacterId
                || sessionManager.GetByCharacterId(memberId) is not { } member)
                continue;

            if (member.Hp > 0
                && PvpRules.SharesPartyWith(caster, member)
                && RegionManager.AreNear(caster, member)
                && Reach.DistanceSquared(caster.X, caster.Z, member.X, member.Z) <= reachSq)
                recipients.Add(member);
        }

        return recipients;
    }

    private static long? Strength(BuffType buffType, MagicType4Data row) => buffType switch
    {
        BuffType.Ac or BuffType.WeaponAc => (long)(row.AcPct > 0 ? row.AcPct - NeutralPercent : 0) * short.MaxValue + row.Ac,
        BuffType.Resistances or BuffType.Warding
            => new[] { row.FireR, row.ColdR, row.LightningR, row.MagicR, row.PoisonR, row.DiseaseR }.Max(),
        BuffType.HpMp => (long)(row.MaxHPPct > NeutralPercent ? row.MaxHPPct - NeutralPercent : 0) * short.MaxValue + row.MaxHP,
        BuffType.AbsorbShield or BuffType.DeathWard or BuffType.HealingBoost or BuffType.DamageCut => row.SpecialAmount,
        BuffType.Stats => row.Str + row.Sta + row.Dex + row.Intel + row.Cha,
        BuffType.Damage => row.Attack,
        BuffType.AttackSpeed => row.AttackSpeed,
        BuffType.Speed => row.Speed,
        BuffType.Accuracy => row.AvoidRate + row.HitRate,
        _ => null,
    };
}
