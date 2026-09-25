using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;

namespace LibreKO.Game.World;

public static class PhantomSkills
{
    public static bool IsArea(MagicData magic) => (SkillMoral)magic.Moral == SkillMoral.AreaFriend;

    public static List<MagicData> Pick(IEnumerable<MagicData> magic, Func<MagicData, bool> usable, int count)
    {
        var candidates = magic
            .Where(skill => skill.UseItem == 0
                && skill.PrimaryType is MagicSkillType.OverTime or MagicSkillType.Buff
                && IsFriendly((SkillMoral)skill.Moral)
                && usable(skill))
            .OrderBy(skill => skill.Id)
            .ToList();

        List<MagicData> picked = [];
        var effects = new HashSet<short>();
        if (candidates.FirstOrDefault(IsArea) is { } area)
        {
            picked.Add(area);
            effects.Add(area.TargetEffect);
        }

        foreach (var skill in candidates)
        {
            if (picked.Count >= count)
                break;
            if (effects.Add(skill.TargetEffect))
                picked.Add(skill);
        }

        return picked;
    }

    private static bool IsFriendly(SkillMoral moral) => moral is SkillMoral.Self or SkillMoral.FriendWithMe
        or SkillMoral.FriendExceptMe or SkillMoral.Party or SkillMoral.PartyAll or SkillMoral.AreaFriend;
}
