using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Configuration;
using LibreKO.Game.World;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Catalog;

internal sealed class CatalogContentFilter(
    IOptions<GameServerSettings> options,
    IHostEnvironment environment,
    ILogger<CatalogContentFilter> logger) : IGameContentFilter, IContentCatalogSource, IItemRemap
{
    private const short NeutralPercent = 100;
    private const short StoppedSpeed = 0;
    private const byte RolledHit = 0;
    private const byte PartyBuffRadius = 30;
    private const int NoItem = 0;
    private const byte InstantCast = 0;
    private const byte SingleArrow = 1;
    private const short PoisonMarker = -1;
    private const byte NoDuration = 0;
    private const byte NoRadius = 0;

    public ContentCatalog? Current { get; private set; }

    public int Resolve(int itemId) => Current?.Resolve(itemId) ?? itemId;

    public bool IsRetired(int itemId) => Current?.IsRetired(itemId) ?? false;

    public IReadOnlyDictionary<short, CoefficientData> FilterCoefficients(
        IReadOnlyDictionary<short, CoefficientData> coefficients)
    {
        var playStyles = options.Value.PlayStyles;
        var staff = playStyles.Spells.StaffCoefficient;
        if (!playStyles.Enabled || (playStyles.AttackStats.Count == 0 && staff <= 0))
            return coefficients;

        var tuned = new Dictionary<short, CoefficientData>(coefficients.Count);
        foreach (var (classId, retail) in coefficients)
        {
            var copy = ShallowCopy(retail);
            copy.AttackStat = playStyles.AttackStats.GetValueOrDefault(CatalogClasses.Of(classId));
            if (staff > 0 && ClassIdHelper.IsMage(classId))
                copy.Staff = staff;
            tuned[classId] = copy;
        }

        return tuned;
    }

    public IReadOnlyDictionary<int, ItemData> FilterItems(IReadOnlyDictionary<int, ItemData> items)
    {
        var settings = options.Value.Catalog;
        if (!settings.Enabled)
            return items;

        var catalog = ContentCatalog.Load(ResolveDirectory(settings));
        Current = catalog;
        var kept = new Dictionary<int, ItemData>(catalog.ItemIds.Count);
        var unknown = new List<int>();
        foreach (var itemId in catalog.ItemIds)
        {
            if (items.TryGetValue(itemId, out var item))
                kept[itemId] = item;
            else
                unknown.Add(itemId);
        }

        foreach (var (itemId, item) in items)
        {
            if (catalog.Keeps(itemId))
                kept.TryAdd(itemId, item);
        }

        if (unknown.Count > 0)
        {
            logger.LogWarning(
                "The content catalog lists {Count} items the item table does not have, the lowest being {First}",
                unknown.Count, unknown.Min());
        }

        logger.LogInformation("The content catalog keeps {Kept} of {Total} items", kept.Count, items.Count);
        return kept;
    }

    public IReadOnlyDictionary<int, MagicData> FilterMagic(IReadOnlyDictionary<int, MagicData> magic)
    {
        if (Current == null)
            return magic;

        var tuned = new Dictionary<int, MagicData>(magic);
        foreach (var skill in Current.Skills.Values)
        {
            if (!magic.TryGetValue(skill.Id, out var retail))
            {
                if (skill.IsTuned)
                    throw new InvalidOperationException($"The content catalog tunes skill {skill.Id}, which the magic table does not have.");
                continue;
            }

            if (!skill.IsTuned && retail.UseItem == NoItem)
                continue;

            var copy = ShallowCopy(retail);
            copy.UseItem = NoItem;
            copy.Msp = skill.Msp ?? copy.Msp;
            copy.ReCastTime = skill.Cooldown ?? copy.ReCastTime;
            if (skill.Page != CatalogSkillPage.Basic)
                copy.ItemGroup = Protocol.MagicWeaponRequirement.NoWeaponNeeded;

            if (skill.Casts)
            {
                copy.Type1 = (byte)MagicSkillType.OverTime;
                copy.Type2 = (byte)MagicSkillType.None;
            }
            else if (skill.Strike != null && skill.Curse != null)
            {
                copy.Type2 = (byte)(skill.Curse.Kind == CatalogCurseKind.Poison ? MagicSkillType.OverTime : MagicSkillType.Buff);
            }
            else if (skill.Buff != null || skill.Curse != null || skill.Steps || skill.Leap != null)
            {
                copy.Type1 = (byte)MagicSkillType.Buff;
                copy.Type2 = (byte)MagicSkillType.None;
            }
            else if (skill.Stealth != null)
            {
                copy.Type1 = (byte)MagicSkillType.Stealth;
                copy.Type2 = (byte)MagicSkillType.None;
            }
            else if (skill.Heal != null)
            {
                copy.Type1 = (byte)MagicSkillType.OverTime;
                copy.Type2 = (byte)MagicSkillType.None;
            }
            else if (skill.Revive != null)
            {
                copy.Type1 = (byte)MagicSkillType.Special;
                copy.Type2 = (byte)MagicSkillType.None;
            }
            else if (skill.Strike != null)
            {
                copy.Type2 = (byte)MagicSkillType.None;
            }

            if (skill.Field is { } field)
                copy.Moral = (byte)(field.AroundCaster ? SkillMoral.SelfArea : SkillMoral.AreaEnemy);
            else if (skill.Curse != null || skill.Steps || skill.Spell != null)
                copy.Moral = (byte)SkillMoral.Enemy;
            else if (skill.Heal is { } heal)
                copy.Moral = (byte)MoralOf(heal.Shape);
            else if (skill.Revive != null)
                copy.Moral = (byte)SkillMoral.CorpseFriend;
            else if (skill.Buff?.Party == true)
                copy.Moral = (byte)SkillMoral.PartyAll;
            else if (skill.Buff?.Ally == true)
                copy.Moral = (byte)SkillMoral.FriendWithMe;
            else if (skill.Buff != null || skill.Leap != null || skill.Stealth != null)
                copy.Moral = (byte)SkillMoral.Self;

            copy.CastTime = skill.Cast ?? copy.CastTime;
            if (skill.Steps || skill.Leap != null || skill.Stealth?.Vanish == true)
                copy.CastTime = InstantCast;

            copy.Range = skill.Dash ?? copy.Range;

            tuned[skill.Id] = copy;
        }

        return tuned;
    }

    public IReadOnlyDictionary<int, MagicType4Data> FilterBuffs(IReadOnlyDictionary<int, MagicType4Data> buffs)
    {
        if (Current == null)
            return buffs;

        var tuned = new Dictionary<int, MagicType4Data>(buffs);
        foreach (var skill in Current.Skills.Values.Where(skill =>
            skill.Curse is { Kind: not CatalogCurseKind.Poison } || skill.Steps || skill.Leap != null))
            tuned[skill.Id] = skill.Curse is { } curse ? CurseRow(skill.Id, curse) : NeutralBuff(skill.Id);

        foreach (var skill in Current.Skills.Values.Where(skill => skill.Field?.Curse != null))
            tuned[skill.Id] = CurseRow(skill.Id, skill.Field!.Curse!);

        foreach (var skill in Current.Skills.Values.Where(skill => skill.Buff != null))
        {
            var buff = skill.Buff!;
            var row = buffs.TryGetValue(skill.Id, out var retail) ? ShallowCopy(retail) : NeutralBuff(skill.Id);
            row.BuffType = buff.BuffType;
            row.Duration = buff.Duration;
            row.Ac = buff.Ac ?? row.Ac;
            row.AcPct = buff.AcPct ?? row.AcPct;
            row.Attack = buff.Attack ?? row.Attack;
            row.Str = buff.Str ?? row.Str;
            row.Dex = buff.Dex ?? row.Dex;
            row.Cha = buff.Cha ?? row.Cha;
            row.Speed = buff.Speed ?? row.Speed;
            row.AttackSpeed = buff.AttackSpeed ?? row.AttackSpeed;
            row.AvoidRate = buff.Evasion ?? row.AvoidRate;
            row.SpecialAmount = buff.Lifesteal ?? buff.Shield ?? buff.Rescue ?? buff.Healing ?? buff.Guard ?? buff.ManaShield
                ?? row.SpecialAmount;
            if (buff.MaxHpPct is { } maxHpPct)
                row.MaxHPPct = (byte)maxHpPct;
            if (buff.Party)
                row.Radius = PartyBuffRadius;
            if (buff.Resist is { } resist)
                row.FireR = row.ColdR = row.LightningR = row.MagicR = row.DiseaseR = row.PoisonR = resist;
            tuned[skill.Id] = row;
        }

        return tuned;
    }

    public IReadOnlyDictionary<int, MagicType1Data> FilterStrikes(IReadOnlyDictionary<int, MagicType1Data> strikes)
    {
        if (Current == null)
            return strikes;

        var tuned = new Dictionary<int, MagicType1Data>(strikes);
        foreach (var skill in Current.Skills.Values.Where(skill => skill.Strike != null && !skill.Shoots))
        {
            if (!strikes.TryGetValue(skill.Id, out var retail))
                throw new InvalidOperationException($"The content catalog gives skill {skill.Id} a strike, but it has no melee row.");

            var row = ShallowCopy(retail);
            row.HitType = RolledHit;
            row.Hit = skill.Strike!.Hit;
            row.AddDamage = skill.Strike.TrueDamage;
            tuned[skill.Id] = row;
        }

        return tuned;
    }

    public IReadOnlyDictionary<int, MagicType2Data> FilterVolleys(IReadOnlyDictionary<int, MagicType2Data> volleys)
    {
        if (Current == null)
            return volleys;

        var tuned = new Dictionary<int, MagicType2Data>(volleys);
        foreach (var skill in Current.Skills.Values.Where(skill => skill.Shoots))
        {
            if (!volleys.TryGetValue(skill.Id, out var retail))
                throw new InvalidOperationException($"The content catalog gives skill {skill.Id} a shot, but it has no archery row.");

            var row = ShallowCopy(retail);
            row.HitType = RolledHit;
            row.HitRate = NeutralPercent;
            row.AddDamage = skill.Strike!.Hit;
            row.NeedArrow = SingleArrow;
            tuned[skill.Id] = row;
        }

        return tuned;
    }

    public IReadOnlyDictionary<int, MagicType3Data> FilterOverTime(IReadOnlyDictionary<int, MagicType3Data> overTime)
    {
        if (Current == null)
            return overTime;

        var tuned = new Dictionary<int, MagicType3Data>(overTime);
        foreach (var skill in Current.Skills.Values.Where(skill => skill.Curse?.Kind == CatalogCurseKind.Poison))
        {
            tuned[skill.Id] = new MagicType3Data
            {
                Id = skill.Id,
                DirectType = (byte)MagicDirectType.Health,
                TimeDamage = PoisonMarker,
                Duration = (byte)skill.Curse!.Duration,
                Attribute = (byte)MagicAttribute.Poison,
            };
        }

        foreach (var skill in Current.Skills.Values.Where(skill => skill.Casts))
        {
            tuned[skill.Id] = new MagicType3Data
            {
                Id = skill.Id,
                DirectType = (byte)MagicDirectType.Health,
                Duration = skill.Field?.Duration ?? NoDuration,
                Radius = skill.Field?.Radius ?? NoRadius,
                Attribute = (byte)(skill.Spell?.Element ?? skill.Field!.Element),
            };
        }

        foreach (var skill in Current.Skills.Values.Where(skill => skill.Heal != null))
        {
            var heal = skill.Heal!;
            tuned[skill.Id] = new MagicType3Data
            {
                Id = skill.Id,
                DirectType = (byte)MagicDirectType.Health,
                TimeDamage = heal.Percent,
                Duration = heal.Duration,
                Radius = heal.Radius,
            };
        }

        return tuned;
    }

    public IReadOnlyDictionary<int, MagicType9Data> FilterStealth(IReadOnlyDictionary<int, MagicType9Data> stealth)
    {
        if (Current == null)
            return stealth;

        var tuned = new Dictionary<int, MagicType9Data>(stealth);
        foreach (var skill in Current.Skills.Values.Where(skill => skill.Stealth != null))
        {
            if (!stealth.TryGetValue(skill.Id, out var retail))
                throw new InvalidOperationException($"The content catalog hides with skill {skill.Id}, but it has no stealth row.");

            var row = ShallowCopy(retail);
            row.StateChange = (byte)MagicStealthType.DispelOnAttack;
            row.Duration = skill.Stealth!.Duration;
            tuned[skill.Id] = row;
        }

        return tuned;
    }

    private static MagicType4Data CurseRow(int skillId, CatalogCurse curse)
    {
        var row = NeutralBuff(skillId);
        row.Duration = curse.Duration;
        var remaining = (short)(NeutralPercent - curse.Amount);
        switch (curse.Kind)
        {
            case CatalogCurseKind.Slow:
                row.BuffType = (byte)BuffType.Speed;
                row.Speed = remaining;
                break;
            case CatalogCurseKind.Stun:
                row.BuffType = (byte)BuffType.Stun;
                row.Speed = StoppedSpeed;
                break;
            case CatalogCurseKind.Silence:
                row.BuffType = (byte)BuffType.SilenceTarget;
                break;
            case CatalogCurseKind.ArmorBreak:
                row.BuffType = (byte)BuffType.ReduceTarget;
                row.AcPct = remaining;
                break;
            case CatalogCurseKind.Weaken:
                row.BuffType = (byte)BuffType.Damage;
                row.Attack = remaining;
                break;
            case CatalogCurseKind.Cripple:
                row.BuffType = (byte)BuffType.AttackSpeed;
                row.AttackSpeed = remaining;
                break;
            case CatalogCurseKind.Root:
                row.BuffType = (byte)BuffType.Freeze;
                row.Speed = StoppedSpeed;
                break;
            case CatalogCurseKind.Mark:
                row.BuffType = (byte)BuffType.ProhibitInvis;
                row.SpecialAmount = curse.Amount;
                break;
            case CatalogCurseKind.Blind:
                row.BuffType = (byte)BuffType.Blind;
                row.SpecialAmount = curse.Amount;
                break;
            case CatalogCurseKind.Frailty:
                row.BuffType = (byte)BuffType.Frailty;
                row.SpecialAmount = curse.Amount;
                break;
            case CatalogCurseKind.Sunder:
                row.BuffType = (byte)BuffType.Sunder;
                row.AcPct = remaining;
                break;
            case CatalogCurseKind.Hex:
                row.BuffType = (byte)BuffType.Hex;
                row.FireR = row.ColdR = row.LightningR = row.MagicR = row.DiseaseR = row.PoisonR = (short)-curse.Amount;
                break;
        }

        return row;
    }

    private static SkillMoral MoralOf(CatalogHealShape shape) => shape switch
    {
        CatalogHealShape.Ground => SkillMoral.AreaFriend,
        CatalogHealShape.Party => SkillMoral.PartyAll,
        _ => SkillMoral.FriendWithMe,
    };

    private static MagicType4Data NeutralBuff(int skillId) => new()
    {
        Id = skillId,
        AttackSpeed = NeutralPercent,
        Speed = NeutralPercent,
        AcPct = NeutralPercent,
        Attack = NeutralPercent,
        MagicAttack = NeutralPercent,
        MaxHPPct = (byte)NeutralPercent,
        MaxMPPct = (byte)NeutralPercent,
        HitRate = NeutralPercent,
        AvoidRate = NeutralPercent,
        ExpPct = NeutralPercent,
    };

    private static T ShallowCopy<T>(T source) where T : class, new()
    {
        var copy = new T();
        foreach (var property in typeof(T).GetProperties().Where(property => property.CanRead && property.CanWrite))
            property.SetValue(copy, property.GetValue(source));
        return copy;
    }

    private string ResolveDirectory(ContentCatalogSettings settings)
    {
        var directory = Path.GetFullPath(settings.Directory, environment.ContentRootPath);
        return Directory.Exists(directory)
            ? directory
            : throw new InvalidOperationException(
                $"The content catalog is enabled but its folder {directory} does not exist.");
    }
}
