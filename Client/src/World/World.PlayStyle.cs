﻿using System.Collections.Generic;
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
    }

    private void PlayStyleDispose()
    {
        Net.I.PlayStyleLayoutEvent -= OnPlayStyleLayout;
        Net.I.PlayStyleStateEvent -= OnPlayStyleState;
        Net.I.LevelChangeEvent -= OnPlayStyleLevel;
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

    private int RankedSkill(int id) => Net.I.PlayStyles.CurrentRank(id, Sheet.Level, IsMasterClass);

    private bool SkillUsableNow(SkillData.Skill s) =>
        !Net.I.PlayStyles.TryGet(s.Id, out var styled) || Net.I.PlayStyles.IsUsable(styled);
}
