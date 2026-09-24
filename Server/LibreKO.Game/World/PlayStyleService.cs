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
    MagicAccess Access(UserSession session, MagicData magic);
    bool IsLearned(UserSession session, MagicData magic);
    void EnsureSeeded(UserSession session);
    Task CreditKillExperienceAsync(UserSession session, long experience);
    Task RefreshActiveStyleAsync(UserSession session);
    IReadOnlyList<Packet> BuildLoginPackets(UserSession session);
}

public sealed class PlayStyleService(
    IOptions<GameServerSettings> settings,
    IContentCatalogSource catalogSource,
    IGameDataService gameData) : IPlayStyleService
{
    private const int FirstClassTree = 5;
    private const int SecondClassTree = 6;
    private const int ThirdClassTree = 7;

    public bool Enabled => settings.Value.PlayStyles.Enabled && catalogSource.Current != null;

    public WeaponStyle ActiveStyle(UserSession session)
    {
        var catalog = catalogSource.Current;
        if (catalog == null)
            return WeaponStyle.None;

        var style = StyleIn(catalog, session, InventoryConstants.RightHand);
        if (style == WeaponStyle.None)
            style = StyleIn(catalog, session, InventoryConstants.LeftHand);

        return style.BelongsTo(session.Class) ? style : WeaponStyle.None;
    }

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

        return skill.Page switch
        {
            CatalogSkillPage.Basic => session.Level >= skill.Requirement,
            CatalogSkillPage.Style => ActiveStyle(session) == skill.Style
                && session.Styles.LevelAt(skill.Style.SlotOf()) >= skill.Requirement,
            CatalogSkillPage.Mastery => ClassIdHelper.IsMastered(session.Class)
                && session.Level >= ProgressionTable.MasteryMasterLevel + skill.Requirement,
            _ => false,
        };
    }

    public void EnsureSeeded(UserSession session)
    {
        if (!Enabled || session.Styles.IsSeeded)
            return;

        var points = session.SkillPoints;
        var (first, second) = ClassIdHelper.IsWarrior(session.Class) || ClassIdHelper.IsRogue(session.Class)
            ? (points[SecondClassTree], points[FirstClassTree])
            : ClassIdHelper.IsMage(session.Class)
                ? (points[FirstClassTree], Math.Max(points[SecondClassTree], points[ThirdClassTree]))
                : (Math.Max(points[FirstClassTree], points[SecondClassTree]), points[ThirdClassTree]);

        session.Styles.Set(0, Math.Min(first, session.Level), 0);
        session.Styles.Set(1, Math.Min(second, session.Level), 0);
    }

    public async Task CreditKillExperienceAsync(UserSession session, long experience)
    {
        if (!Enabled || experience <= 0)
            return;

        var slot = ActiveStyle(session).SlotOf();
        if (slot < 0)
            return;

        session.WithLock(s =>
        {
            var level = s.Styles.LevelAt(slot);
            var banked = s.Styles.ExperienceAt(slot) + experience;
            while (level < s.Level && banked >= RequiredExperience(level))
            {
                banked -= RequiredExperience(level);
                level++;
            }

            s.Styles.Set(slot, level, Math.Min(banked, RequiredExperience(level)));
            return true;
        });

        await session.Client.SendPacket(BuildState(session));
    }

    public async Task RefreshActiveStyleAsync(UserSession session)
    {
        if (!Enabled)
            return;

        var active = ActiveStyle(session);
        if (active == session.ReportedStyle)
            return;

        await session.Client.SendPacket(BuildState(session));
    }

    public IReadOnlyList<Packet> BuildLoginPackets(UserSession session)
    {
        if (!Enabled)
            return [];

        EnsureSeeded(session);
        var layout = catalogSource.Current!.Skills.Values
            .Where(skill => skill.IsOpenTo(session.Class))
            .OrderBy(skill => skill.Page)
            .ThenBy(skill => skill.Style)
            .ThenBy(skill => skill.Requirement)
            .ThenBy(skill => skill.Id)
            .Select(skill => new PlayStylePacketWriter.LayoutEntry(
                skill.Id, (byte)skill.Page, (byte)skill.Style, skill.Requirement))
            .ToList();

        return [PlayStylePacketWriter.Layout(layout), BuildState(session)];
    }

    private Packet BuildState(UserSession session)
    {
        var active = ActiveStyle(session);
        session.ReportedStyle = active;
        var styles = new List<PlayStylePacketWriter.StyleEntry>(WeaponStyles.PerClass);
        for (var slot = 0; slot < WeaponStyles.PerClass; slot++)
        {
            var level = session.Styles.LevelAt(slot);
            styles.Add(new PlayStylePacketWriter.StyleEntry(
                (byte)WeaponStyles.StyleAt(session.Class, slot),
                level,
                session.Styles.ExperienceAt(slot),
                RequiredExperience(level)));
        }

        return PlayStylePacketWriter.State((byte)active, styles);
    }

    private long RequiredExperience(byte level) => gameData.GetMaxExpForLevel(level);

    private CatalogSkill? SkillOf(MagicData magic) =>
        catalogSource.Current?.Skills.GetValueOrDefault(magic.Id);

    private static WeaponStyle StyleIn(ContentCatalog catalog, UserSession session, int slot)
    {
        var item = session.Inventory[slot];
        return item.IsEmpty ? WeaponStyle.None : catalog.StyleOf(item.ItemId);
    }
}
