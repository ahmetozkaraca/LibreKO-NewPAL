using System.Collections.Generic;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private readonly Dictionary<int, int> _hotPageByStyle = new();
    private int _hotPageStyle;

    private void PlayStyleInit()
    {
        _hotPageStyle = Net.I.PlayStyles.ActiveStyle;
        Net.I.PlayStyleLayoutEvent += OnPlayStyleLayout;
        Net.I.PlayStyleStateEvent += OnPlayStyleState;
        Net.I.LevelChangeEvent += OnPlayStyleLevel;
        Net.I.OpeningEvent += OnOpening;
        Net.I.RiposteEvent += OnRiposte;
        Net.I.CooldownResetEvent += OnCooldownReset;
        Net.I.SanctuaryEvent += OnSanctuary;
        Net.I.FieldEvent += OnField;
    }

    private void PlayStyleDispose()
    {
        Net.I.PlayStyleLayoutEvent -= OnPlayStyleLayout;
        Net.I.PlayStyleStateEvent -= OnPlayStyleState;
        Net.I.LevelChangeEvent -= OnPlayStyleLevel;
        Net.I.OpeningEvent -= OnOpening;
        Net.I.RiposteEvent -= OnRiposte;
        Net.I.CooldownResetEvent -= OnCooldownReset;
        Net.I.SanctuaryEvent -= OnSanctuary;
        Net.I.FieldEvent -= OnField;
    }

    private void OnOpening(int targetId, int conditions) => Floaters.Status(targetId, PlayStyles.OpeningText(conditions));

    private void OnRiposte(int seconds) => Floaters.Status(_myId, $"Riposte {seconds}s");

    private void OnCooldownReset(int cooldownKey)
    {
        _skillReady.Remove(cooldownKey);
        RefreshSkillsEnabled();
    }

    private void OnPlayStyleLevel(int level, int statPoints, int skillPool, long maxExp, long exp, int maxHp, int hp, int maxMp, int mp)
    {
        if (!Net.I.PlayStyles.HasLayout) return;
        Callable.From(OnPlayStyleLayout).CallDeferred();
    }

    private void OnPlayStyleLayout()
    {
        RebuildSkillWindow();
        RefreshHotbar();
    }

    private void OnPlayStyleState(bool styleChanged)
    {
        RefreshSkillsEnabled();
        if (!styleChanged) return;

        int style = Net.I.PlayStyles.ActiveStyle;
        _hotPageByStyle[_hotPageStyle] = _hotPage;
        _hotPageStyle = style;
        int slot = PlayStyles.SlotOf(style);
        if (_hotPageByStyle.TryGetValue(style, out int page))
            SetHotPage(page);
        else if (slot >= 0)
            SetHotPage(slot);
    }

    private bool IsMasterClass => CharacterClassCatalog.Tier(_selfClass) == CharacterClassCatalog.TierMaster;


    private bool SkillUsableNow(SkillData.Skill s) =>
        !Net.I.PlayStyles.TryGet(s.Id, out var styled) || Net.I.PlayStyles.IsUsable(styled);

    private static string StanceNotice(SkillData.Skill s) =>
        Net.I.PlayStyles.TryGet(s.Id, out var styled) && styled.Need != PlayStyles.StanceNeed.Any
            ? $"{s.Name} cannot be used without: {PlayStyles.StanceName(styled.Need)}."
            : $"{s.Name} cannot be used in your current stance.";
}
