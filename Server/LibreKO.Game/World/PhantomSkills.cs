using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Game.Protocol;

namespace LibreKO.Game.World;

public enum PhantomPreset : byte
{
    Auto,
    Buff,
    Heal,
    Debuff,
    Area,
    Bolt,
    Melee,
    Nova,
    Mixed,
    All,
}

public enum PhantomAim : byte
{
    Self,
    AllyOrSelf,
    Ally,
    Enemy,
    Area,
}

public static class PhantomSkills
{
    public const short NovaLevel = 60;
    public const string ProjectileAlias = "projectile";

    private const int MixedPerKind = 4;
    private const int NoItem = 0;
    private const short NoEffect = 0;

    private static readonly PhantomPreset[] MixedKinds =
    [
        PhantomPreset.Nova,
        PhantomPreset.Area,
        PhantomPreset.Bolt,
        PhantomPreset.Melee,
        PhantomPreset.Debuff,
        PhantomPreset.Heal,
        PhantomPreset.Buff,
    ];

    public static bool IsArea(MagicData magic) => Aim(magic) == PhantomAim.Area;

    public static PhantomAim? Aim(MagicData magic) => (SkillMoral)magic.Moral switch
    {
        SkillMoral.Self or SkillMoral.Party or SkillMoral.PartyAll => PhantomAim.Self,
        SkillMoral.FriendWithMe => PhantomAim.AllyOrSelf,
        SkillMoral.FriendExceptMe => PhantomAim.Ally,
        SkillMoral.Enemy => PhantomAim.Enemy,
        SkillMoral.AreaEnemy or SkillMoral.AreaFriend or SkillMoral.AreaAll or SkillMoral.SelfArea => PhantomAim.Area,
        _ => null,
    };

    public static bool IsShowable(MagicData magic, Func<short, bool> allowsClass)
    {
        var owner = MagicSkillRequirement.OwnerClassOf(magic);
        return magic.UseItem == NoItem
            && magic.PrimaryType is MagicSkillType.Melee or MagicSkillType.OverTime or MagicSkillType.Buff
            && (magic.FlyingEffect != NoEffect || magic.TargetEffect != NoEffect)
            && Aim(magic) != null
            && MagicSkillRequirement.AccessFor(magic, owner) == MagicAccess.Granted
            && allowsClass(owner);
    }

    public static bool IsNova(MagicData magic) =>
        ClassIdHelper.IsMage(MagicSkillRequirement.OwnerClassOf(magic))
        && magic.PrimaryType == MagicSkillType.OverTime
        && (SkillMoral)magic.Moral == SkillMoral.AreaEnemy
        && magic.SkillLevel == NovaLevel;

    public static string NameOf(PhantomPreset preset) => preset.ToString().ToLowerInvariant();

    public static bool TryParse(string word, out PhantomPreset preset)
    {
        PhantomPreset? match = word.Equals(ProjectileAlias, StringComparison.OrdinalIgnoreCase)
            ? PhantomPreset.Bolt
            : Enum.GetValues<PhantomPreset>()
                .Where(candidate => NameOf(candidate).Equals(word, StringComparison.OrdinalIgnoreCase))
                .Cast<PhantomPreset?>()
                .FirstOrDefault();
        preset = match.GetValueOrDefault();
        return match.HasValue;
    }

    public static List<MagicData> Preset(PhantomPreset preset, IEnumerable<MagicData> magic, Func<short, bool> allowsClass)
    {
        var showable = magic.Where(skill => IsShowable(skill, allowsClass)).OrderBy(skill => skill.Id).ToList();
        return preset == PhantomPreset.Mixed ? Mix(showable) : showable.Where(skill => Fits(preset, skill)).ToList();
    }

    public static List<MagicData> Pick(IEnumerable<MagicData> magic, Func<MagicData, bool> usable, int count)
    {
        var candidates = magic
            .Where(skill => skill.UseItem == NoItem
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

    private static bool Fits(PhantomPreset preset, MagicData skill)
    {
        var moral = (SkillMoral)skill.Moral;
        return preset switch
        {
            PhantomPreset.Buff => skill.PrimaryType == MagicSkillType.Buff && IsFriendly(moral),
            PhantomPreset.Heal => skill.PrimaryType == MagicSkillType.OverTime && IsFriendly(moral),
            PhantomPreset.Debuff => skill.PrimaryType == MagicSkillType.Buff && IsHostile(moral),
            PhantomPreset.Area => IsHostile(moral) && IsArea(skill),
            PhantomPreset.Bolt => skill.FlyingEffect != NoEffect,
            PhantomPreset.Melee => skill.PrimaryType == MagicSkillType.Melee && IsHostile(moral),
            PhantomPreset.Nova => IsNova(skill),
            PhantomPreset.All => true,
            _ => false,
        };
    }

    private static List<MagicData> Mix(List<MagicData> showable)
    {
        var shown = new HashSet<(short, short)>();
        List<List<MagicData>> kinds = [];
        foreach (var kind in MixedKinds)
        {
            var fresh = showable
                .Where(skill => Fits(kind, skill) && !shown.Contains(LookOf(skill)))
                .DistinctBy(LookOf)
                .ToList();
            var chosen = Spread(fresh, MixedPerKind);
            shown.UnionWith(chosen.Select(LookOf));
            kinds.Add(chosen);
        }

        List<MagicData> mixed = [];
        for (var round = 0; round < MixedPerKind; round++)
            mixed.AddRange(kinds.Where(kind => round < kind.Count).Select(kind => kind[round]));
        return mixed;
    }

    private static List<MagicData> Spread(List<MagicData> skills, int count) => skills.Count <= count
        ? skills
        : Enumerable.Range(0, count).Select(slot => skills[slot * skills.Count / count]).ToList();

    private static (short Flying, short Target) LookOf(MagicData skill) => (skill.FlyingEffect, skill.TargetEffect);

    private static bool IsFriendly(SkillMoral moral) => moral is SkillMoral.Self or SkillMoral.FriendWithMe
        or SkillMoral.FriendExceptMe or SkillMoral.Party or SkillMoral.PartyAll or SkillMoral.AreaFriend;

    private static bool IsHostile(SkillMoral moral) => moral is SkillMoral.Enemy or SkillMoral.AreaEnemy or SkillMoral.SelfArea;
}
