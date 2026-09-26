using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public interface IPlayStyleService
{
    bool Enabled { get; }
    WeaponStyle ActiveStyle(UserSession session);
    bool IsUsable(UserSession session, WeaponStyle style);
    MagicAccess Access(UserSession session, MagicData magic);
    bool IsLearned(UserSession session, MagicData magic);
    bool CastsInsteadOfSwinging(UserSession session);
    Task RefreshActiveStyleAsync(UserSession session);
    IReadOnlyList<Packet> BuildLoginPackets(UserSession session);
}

public sealed class PlayStyleService(
    IOptions<GameServerSettings> settings,
    IContentCatalogSource catalogSource,
    IGameDataService gameData) : IPlayStyleService
{
    private const short NoDuration = 0;
    private const byte NoBuffType = 0;
    private const short NeutralSpeed = 100;
    private const byte ForeignPage = 3;
    private const byte NoRadius = 0;
    private const int NoRecoveryKey = 0;
    private const short NoRecovery = 0;
    private const string HitToken = "{Hit}";

    public bool Enabled => settings.Value.PlayStyles.Enabled && catalogSource.Current != null;

    public WeaponStyle ActiveStyle(UserSession session)
    {
        var wielded = WieldedStyle(session);
        var guard = ClassStyles(session.Class).FirstOrDefault(style => style.GateOf() == StyleGate.ShieldRaised);
        if (guard != WeaponStyle.None && session.ShieldRaised)
            return guard;

        var armed = ClassStyles(session.Class).FirstOrDefault(style => style.GateOf() == StyleGate.Armed);
        if (armed != WeaponStyle.None && wielded != WeaponStyle.None)
            return armed;

        return wielded.GateOf() == StyleGate.Open ? WeaponStyle.None : wielded;
    }

    public bool IsUsable(UserSession session, WeaponStyle style) => style.GateOf() switch
    {
        StyleGate.Open => true,
        StyleGate.ShieldRaised => session.ShieldRaised,
        StyleGate.Armed => WieldedStyle(session) != WeaponStyle.None,
        _ => WieldedStyle(session) == style,
    };

    public MagicAccess Access(UserSession session, MagicData magic)
    {
        if (magic.UseItem != 0)
            return MagicAccess.Granted;

        if (SkillOf(magic) is { } skill)
            return skill.IsOpenTo(session.Class) ? MagicAccess.Granted : MagicAccess.Forged;

        var retail = MagicSkillRequirement.AccessFor(magic, session.Class);
        return retail == MagicAccess.Granted ? MagicAccess.Unavailable : retail;
    }

    public bool IsLearned(UserSession session, MagicData magic)
    {
        if (SkillOf(magic) is not { } skill)
            return MagicSkillRequirement.IsMet(magic, session.Level, session.SkillPoints);

        return Unlocked(session, skill)
            && (skill.Page != CatalogSkillPage.Style || IsUsable(session, skill.Style))
            && CombatStances.Of(session, gameData).Allows(skill.Stance);
    }

    public bool CastsInsteadOfSwinging(UserSession session) =>
        Enabled && catalogSource.Current!.Skills.Values.Any(skill => skill.Auto && skill.IsOpenTo(session.Class));

    public async Task RefreshActiveStyleAsync(UserSession session)
    {
        if (!Enabled || ReportFor(session) == session.ReportedStyle)
            return;

        await session.Client.SendPacket(BuildState(session));
    }

    public IReadOnlyList<Packet> BuildLoginPackets(UserSession session)
    {
        if (!Enabled)
            return [];

        var catalog = catalogSource.Current!;
        var skills = catalog.Skills.Values
            .Where(skill => skill.IsOpenTo(session.Class) || LandsOnOthers(skill))
            .OrderBy(skill => !skill.IsOpenTo(session.Class))
            .ThenBy(skill => skill.Page)
            .ThenBy(skill => skill.Style)
            .ThenBy(skill => skill.Requirement)
            .ThenBy(skill => skill.Id)
            .ToList();

        var layout = new List<PlayStylePacketWriter.LayoutEntry>(skills.Count);
        foreach (var skill in skills)
        {
            if (gameData.GetMagic(skill.Id) is not { } magic)
                continue;

            var buff = gameData.MagicType4Table.GetValueOrDefault(skill.Id);
            var recovery = catalog.RecoveryOf(skill.Id);

            layout.Add(new PlayStylePacketWriter.LayoutEntry(
                skill.Id,
                skill.IsOpenTo(session.Class) ? (byte)skill.Page : ForeignPage,
                (byte)skill.Style,
                skill.Requirement,
                (byte)skill.Side,
                (byte)skill.Stance,
                magic.Type1,
                magic.Type2,
                magic.CastTime,
                magic.ItemGroup,
                magic.Msp,
                magic.ReCastTime,
                buff?.Duration ?? OverTimeDuration(skill.Id),
                buff?.BuffType ?? NoBuffType,
                buff?.Speed ?? NeutralSpeed,
                skill.Icon ?? skill.Id,
                catalog.CooldownKeyOf(skill.Id),
                magic.Range,
                magic.Moral,
                skill.Heal?.Radius ?? skill.Field?.Radius ?? NoRadius,
                recovery?.Key ?? NoRecoveryKey,
                recovery?.Tenths ?? NoRecovery,
                skill.Auto,
                skill.Title ?? string.Empty,
                Describe(skill)));
        }

        return [PlayStylePacketWriter.Layout(layout), BuildState(session)];
    }

    private string Describe(CatalogSkill skill) =>
        skill.Spell is { } spell && skill.Description != null
            ? skill.Description.Replace(HitToken, settings.Value.PlayStyles.Spells.HitOf(spell).ToString())
            : skill.Description ?? string.Empty;

    private static bool LandsOnOthers(CatalogSkill skill) =>
        skill.Curse != null || skill.Buff != null || skill.Heal != null || skill.Stealth?.Party == true
        || skill.Field?.Curse != null;

    private short OverTimeDuration(int skillId) =>
        gameData.MagicType3Table.TryGetValue(skillId, out var overTime) ? overTime.Duration : NoDuration;

    private static bool Unlocked(UserSession session, CatalogSkill skill) =>
        session.Level >= skill.Requirement
        && (skill.Page != CatalogSkillPage.Mastery || ClassIdHelper.IsMastered(session.Class));

    private Packet BuildState(UserSession session)
    {
        session.ReportedStyle = ReportFor(session);
        return PlayStylePacketWriter.State(
            (byte)session.ReportedStyle.Active, session.ReportedStyle.Usable, (byte)session.ReportedStyle.Stance);
    }

    private StyleReport ReportFor(UserSession session)
    {
        byte usable = 0;
        for (var slot = 0; slot < WeaponStyles.PerClass; slot++)
        {
            if (IsUsable(session, WeaponStyles.StyleAt(session.Class, slot)))
                usable |= (byte)(1 << slot);
        }

        return new StyleReport(ActiveStyle(session), usable, CombatStances.Of(session, gameData));
    }

    private static IEnumerable<WeaponStyle> ClassStyles(short classId) =>
        Enumerable.Range(0, WeaponStyles.PerClass).Select(slot => WeaponStyles.StyleAt(classId, slot));

    private WeaponStyle WieldedStyle(UserSession session)
    {
        var catalog = catalogSource.Current;
        if (catalog == null)
            return WeaponStyle.None;

        var style = StyleIn(catalog, session, InventoryConstants.RightHand);
        return style != WeaponStyle.None ? style : StyleIn(catalog, session, InventoryConstants.LeftHand);
    }

    private CatalogSkill? SkillOf(MagicData magic) =>
        catalogSource.Current?.Skills.GetValueOrDefault(magic.Id);

    private static WeaponStyle StyleIn(ContentCatalog catalog, UserSession session, int slot)
    {
        var item = session.GetEquippedItem(slot);
        return item.IsEmpty ? WeaponStyle.None : catalog.StyleFor(item.ItemId, session.Class);
    }
}
