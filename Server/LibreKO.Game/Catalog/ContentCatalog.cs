using System.Text.Json;
using System.Text.Json.Serialization;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Game.World;

namespace LibreKO.Game.Catalog;

public sealed class ContentCatalog
{
    public const string ItemsFolder = "Items";
    public const string SkillsFile = "Skills.json";
    public const string RemapFile = "Remap.json";
    public const int NoReplacement = 0;
    private const int RecoveryKeyBase = -1000;
    private const short WholePercent = 100;
    private const short HighestBuffPercent = byte.MaxValue;
    private const string FilePattern = "*.json";

    private static readonly HashSet<int> VirtualItems =
    [
        InventoryConstants.ItemGold, InventoryConstants.ItemQuestCount, InventoryConstants.ItemLadderPoint,
        .. InventoryConstants.QuestVirtualRewardIds,
    ];

    private readonly IReadOnlyDictionary<int, int> _remap;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    private ContentCatalog(
        IReadOnlySet<int> itemIds,
        IReadOnlyDictionary<int, WeaponStyle> weaponStyles,
        IReadOnlyDictionary<int, WeaponStyle> sharedStyles,
        IReadOnlyDictionary<int, byte> tiers,
        IReadOnlyDictionary<int, CatalogSkill> skills,
        IReadOnlyDictionary<int, int> remap)
    {
        ItemIds = itemIds;
        WeaponStyles = weaponStyles;
        SharedStyles = sharedStyles;
        Tiers = tiers;
        Skills = skills;
        _remap = remap;
    }

    public IReadOnlySet<int> ItemIds { get; }

    public IReadOnlyDictionary<int, WeaponStyle> WeaponStyles { get; }

    public IReadOnlyDictionary<int, WeaponStyle> SharedStyles { get; }

    public IReadOnlyDictionary<int, byte> Tiers { get; }

    public IReadOnlyDictionary<int, CatalogSkill> Skills { get; }

    public int CooldownKeyOf(int skillId)
    {
        if (!Skills.TryGetValue(skillId, out var skill))
            return skillId;

        var shared = skill.CooldownGroup != null
            ? Skills.Values.Where(other => other.CooldownGroup == skill.CooldownGroup)
            : skill.Chain != null
                ? Skills.Values.Where(other => other.Chain == skill.Chain)
                : null;
        return shared?.OrderBy(other => other.Requirement).ThenBy(other => other.Id).First().Id ?? skillId;
    }

    public CatalogRecovery? RecoveryOf(int skillId) =>
        Skills.TryGetValue(skillId, out var skill) && skill.Recovery is { } tenths
            ? new CatalogRecovery(RecoveryKeyBase - (int)skill.Class, tenths)
            : null;

    public WeaponStyle StyleOf(int itemId) =>
        WeaponStyles.TryGetValue(itemId, out var style) ? style : WeaponStyle.None;

    public WeaponStyle StyleFor(int itemId, short classId)
    {
        var style = StyleOf(itemId);
        if (style.BelongsTo(classId))
            return style;

        var shared = SharedStyles.GetValueOrDefault(itemId);
        return shared.BelongsTo(classId) ? shared : WeaponStyle.None;
    }

    public byte TierOf(int itemId) =>
        Tiers.TryGetValue(itemId, out var tier) ? tier : CatalogTier.None;

    public bool Keeps(int itemId) => ItemIds.Contains(itemId) || VirtualItems.Contains(itemId);

    public int Resolve(int itemId) =>
        Keeps(itemId) ? itemId : _remap.GetValueOrDefault(itemId, NoReplacement);

    public bool IsRetired(int itemId) =>
        _remap.TryGetValue(itemId, out var replacement) && replacement == NoReplacement;

    public static ContentCatalog Load(string directory)
    {
        var itemsDirectory = Path.Combine(directory, ItemsFolder);
        if (!Directory.Exists(itemsDirectory))
            throw new InvalidOperationException($"The content catalog in {directory} has no {ItemsFolder} folder.");

        var itemIds = new HashSet<int>();
        var weaponStyles = new Dictionary<int, WeaponStyle>();
        var sharedStyles = new Dictionary<int, WeaponStyle>();
        var tiers = new Dictionary<int, byte>();
        foreach (var file in Directory.EnumerateFiles(itemsDirectory, FilePattern).Order(StringComparer.Ordinal))
        {
            foreach (var entry in Read<CatalogItem>(file))
            {
                if (!itemIds.Add(entry.Id))
                    throw new InvalidOperationException(
                        $"Item {entry.Id} is listed more than once in the content catalog ({Path.GetFileName(file)}).");

                if (entry.Style != WeaponStyle.None)
                    weaponStyles[entry.Id] = entry.Style;

                if (entry.SharedStyle != WeaponStyle.None)
                {
                    if (entry.Style == WeaponStyle.None || entry.SharedStyle.ClassOf() == entry.Style.ClassOf())
                        throw new InvalidOperationException(
                            $"Item {entry.Id} in {Path.GetFileName(file)} shares style {entry.SharedStyle}, which needs a style of another class beside it.");

                    sharedStyles[entry.Id] = entry.SharedStyle;
                }

                if (!CatalogTier.IsValid(entry.Tier))
                    throw new InvalidOperationException(
                        $"Item {entry.Id} has tier {entry.Tier} in {Path.GetFileName(file)}; tiers run up to {CatalogTier.Highest}.");

                if (entry.Tier != CatalogTier.None)
                    tiers[entry.Id] = entry.Tier;
            }
        }

        if (itemIds.Count == 0)
            throw new InvalidOperationException($"The content catalog in {itemsDirectory} lists no items.");

        return new ContentCatalog(
            itemIds, weaponStyles, sharedStyles, tiers, LoadSkills(Path.Combine(directory, SkillsFile)), LoadRemap(directory, itemIds));
    }

    private static Dictionary<int, CatalogSkill> LoadSkills(string file)
    {
        var skills = new Dictionary<int, CatalogSkill>();
        if (!File.Exists(file))
            return skills;

        foreach (var skill in Read<CatalogSkill>(file))
        {
            if (!skills.TryAdd(skill.Id, skill))
                throw new InvalidOperationException($"Skill {skill.Id} is listed more than once in {SkillsFile}.");

            var needsStyle = skill.Page == CatalogSkillPage.Style;
            if (needsStyle != (skill.Style != WeaponStyle.None)
                || (needsStyle && skill.Style.ClassOf() != skill.Class)
                || (skill.Page == CatalogSkillPage.Mastery && skill.Class == CatalogClass.All))
                throw new InvalidOperationException(
                    $"Skill {skill.Id} in {SkillsFile} has page {skill.Page}, class {skill.Class} and style {skill.Style}, which do not fit together.");

            if (!HasValidEffects(skill))
                throw new InvalidOperationException(
                    $"Skill {skill.Id} in {SkillsFile} mixes a buff with a strike or a curse, or gives one an impossible value.");
        }

        foreach (var chain in skills.Values.Where(skill => skill.Chain != null).GroupBy(skill => skill.Chain))
        {
            var first = chain.First();
            if (chain.Any(rank => rank.Class != first.Class || rank.Page != first.Page || rank.Style != first.Style)
                || chain.Select(rank => rank.Requirement).Distinct().Count() != chain.Count())
                throw new InvalidOperationException(
                    $"Chain {chain.Key} in {SkillsFile} mixes pages, classes or styles, or repeats a level.");
        }

        foreach (var skill in skills.Values.Where(skill => skill.Buff?.Resets != null))
        {
            if (!skills.Values.Any(other => other.Chain == skill.Buff!.Resets))
                throw new InvalidOperationException(
                    $"Skill {skill.Id} in {SkillsFile} resets chain {skill.Buff!.Resets}, which no skill belongs to.");
        }

        return skills;
    }

    private static bool HasValidEffects(CatalogSkill skill)
    {
        if (skill.Buff != null && (skill.Strike != null || skill.Curse != null))
            return false;

        if (skill.Strike is { } strike && (strike.Hit < 0 || strike.TrueDamage < 0))
            return false;

        if (skill.Finisher && (skill.Strike == null || skill.Shoots))
            return false;

        if (skill.Dash is { } dash && (dash <= 0 || skill.Buff != null || skill.Strike != null))
            return false;

        if (skill.Leap is { } leap
            && (leap <= 0 || skill.Buff != null || skill.Strike != null || skill.Curse != null || skill.Dash != null))
            return false;

        if (skill.Stealth is { } stealth
            && (stealth.Duration <= 0 || skill.Buff != null || skill.Strike != null || skill.Curse != null
                || skill.Dash != null || skill.Leap != null))
            return false;

        if (skill.Strike is { Lifesteal: < 0 or > WholePercent })
            return false;

        if (skill.Heal is { } heal
            && (heal.Percent is <= 0 or > WholePercent || heal.Duration == 0
                || (heal.Shape == CatalogHealShape.Single) != (heal.Radius == 0)
                || skill.Buff != null || skill.Strike != null || skill.Curse != null || skill.Dash != null
                || skill.Leap != null || skill.Stealth != null || skill.Revive != null))
            return false;

        if (skill.Revive is { } revive
            && (revive is <= 0 or > WholePercent || skill.Buff != null || skill.Strike != null || skill.Curse != null
                || skill.Dash != null || skill.Leap != null || skill.Stealth != null))
            return false;

        if (skill.Recovery is <= 0)
            return false;

        if (skill.Casts
            && (skill.Spell != null && skill.Field != null
                || skill.Buff != null || skill.Strike != null || skill.Curse != null || skill.Dash != null
                || skill.Leap != null || skill.Stealth != null || skill.Heal != null || skill.Revive != null))
            return false;

        if (skill.Spell is { } spell && (spell.Hit <= 0 || spell.Element == MagicAttribute.None))
            return false;

        if (skill.Field is { } field
            && (field.Radius == 0 || field.Duration == 0 || field.Burns == (field.Curse != null)
                || field.Burns == (field.Element == MagicAttribute.None)
                || field.Curse is { } fieldCurse && (fieldCurse.Kind == CatalogCurseKind.Poison || !IsValidCurse(fieldCurse))))
            return false;

        if (skill.Auto && skill.Spell is not { Far: true })
            return false;

        if (skill.Buff is { } buff
            && (buff.MaxHpPct is <= WholePercent or > HighestBuffPercent
                || buff.Shield is <= 0 or > WholePercent || buff.Rescue is <= 0 or > WholePercent
                || buff.Healing is <= 0 || buff.Guard is <= 0 or >= WholePercent
                || (buff.Ally && buff.Party)))
            return false;

        return skill.Curse is not { } curse
            || (IsValidCurse(curse) && (curse.Kind != CatalogCurseKind.Poison || skill.Strike != null));
    }

    private static bool IsValidCurse(CatalogCurse curse) =>
        curse.Duration > 0
        && (curse.Kind is CatalogCurseKind.Stun or CatalogCurseKind.Silence or CatalogCurseKind.Root
            || curse.Amount is > 0 and < 100);

    private static Dictionary<int, int> LoadRemap(string directory, HashSet<int> itemIds)
    {
        var remap = new Dictionary<int, int>();
        var file = Path.Combine(directory, RemapFile);
        if (!File.Exists(file))
            return remap;

        foreach (var entry in Read<CatalogRemap>(file))
        {
            if (itemIds.Contains(entry.From) || VirtualItems.Contains(entry.From))
                throw new InvalidOperationException(
                    $"The content catalog file {RemapFile} remaps item {entry.From}, which the catalog keeps.");

            if (entry.To != NoReplacement && !itemIds.Contains(entry.To))
                throw new InvalidOperationException(
                    $"The content catalog file {RemapFile} maps item {entry.From} to {entry.To}, which the catalog does not keep.");

            if (!remap.TryAdd(entry.From, entry.To))
                throw new InvalidOperationException(
                    $"Item {entry.From} is remapped more than once in the content catalog file {RemapFile}.");
        }

        return remap;
    }

    private static List<T> Read<T>(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<List<T>>(File.ReadAllText(file), JsonOptions) ?? [];
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"The content catalog file {Path.GetFileName(file)} is not valid: {exception.Message}", exception);
        }
    }

    private sealed record CatalogItem(
        int Id,
        WeaponStyle Style = WeaponStyle.None,
        WeaponStyle SharedStyle = WeaponStyle.None,
        byte Tier = CatalogTier.None);

    private sealed record CatalogRemap(int From, int To);
}
