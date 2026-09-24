using System.Collections.Generic;
using System.Linq;

namespace LibreKO.Domain;

public sealed class PlayStyles
{
    public const int PerClass = 2;
    public const byte NoChain = 0;

    public const byte LayoutSubOpcode = 1;
    public const byte StateSubOpcode = 2;
    public const int LayoutFixedBytes = 23;

    public enum Page : byte { Basic = 0, Style = 1, Mastery = 2, Foreign = 3 }

    public readonly record struct Entry(int SkillId, Page Page, int Style, int Requirement, byte Chain);

    private readonly List<Entry> _entries = new();
    private readonly Dictionary<int, Entry> _byId = new();

    public bool HasLayout => _entries.Count > 0;
    public int ActiveStyle { get; private set; }
    public byte UsableStyles { get; private set; }

    public void ApplyLayout(IEnumerable<Entry> entries)
    {
        _entries.Clear();
        _byId.Clear();
        foreach (var entry in entries)
        {
            _entries.Add(entry);
            _byId[entry.SkillId] = entry;
        }
    }

    public bool ApplyState(int activeStyle, byte usableStyles)
    {
        bool changed = activeStyle != ActiveStyle;
        ActiveStyle = activeStyle;
        UsableStyles = usableStyles;
        return changed;
    }

    public bool TryGet(int skillId, out Entry entry) => _byId.TryGetValue(skillId, out entry);

    public static bool IsUnlocked(Entry entry, int characterLevel, bool mastered) => entry.Page switch
    {
        Page.Mastery => mastered && characterLevel >= entry.Requirement,
        _ => characterLevel >= entry.Requirement,
    };

    public bool IsUsable(Entry entry)
    {
        if (entry.Page != Page.Style) return true;
        int slot = SlotOf(entry.Style);
        return slot >= 0 && (UsableStyles & (1 << slot)) != 0;
    }

    public int RankOf(int skillId)
    {
        if (!_byId.TryGetValue(skillId, out var entry) || entry.Chain == NoChain) return 0;
        return _entries.Count(rank => rank.Chain == entry.Chain && rank.Requirement <= entry.Requirement);
    }

    public static string RankNumeral(int rank) => rank switch
    {
        <= 0 => "",
        _ => RomanNumerals[System.Math.Min(rank, RomanNumerals.Length) - 1],
    };

    private static readonly string[] RomanNumerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII" };

    public int CooldownKey(int skillId)
    {
        if (!_byId.TryGetValue(skillId, out var entry) || entry.Chain == NoChain) return skillId;
        return _entries.Where(rank => rank.Chain == entry.Chain).MinBy(rank => rank.Requirement).SkillId;
    }

    public List<(string Label, List<int> SkillIds)> Pages()
    {
        var pages = new List<(string, List<int>)>();
        AddPage(pages, "Basic", e => e.Page == Page.Basic);
        foreach (int style in LayoutStyles())
            AddPage(pages, StyleName(style), e => e.Page == Page.Style && e.Style == style);
        AddPage(pages, "Mastery", e => e.Page == Page.Mastery);
        return pages;
    }

    private SortedSet<int> LayoutStyles()
    {
        var styles = new SortedSet<int>();
        foreach (var entry in _entries)
            if (entry.Page == Page.Style) styles.Add(entry.Style);
        return styles;
    }

    public static int SlotOf(int style) => style <= 0 ? -1 : (style - 1) % PerClass;

    public static string StyleName(int style) => style switch
    {
        1 => "Defence",
        2 => "Attack",
        3 => "Assassin",
        4 => "Archer",
        5 => "Fire",
        6 => "Ice & Lightning",
        7 => "Healer",
        8 => "Battle",
        _ => "No style",
    };

    private void AddPage(List<(string, List<int>)> pages, string label, System.Func<Entry, bool> filter)
    {
        var shown = _entries.Where(filter).OrderBy(entry => entry.Requirement).Select(entry => entry.SkillId).ToList();
        if (shown.Count > 0) pages.Add((label, shown));
    }
}
