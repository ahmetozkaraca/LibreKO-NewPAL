using System.Collections.Generic;
using System.Linq;

namespace LibreKO.Domain;

public sealed class PlayStyles
{
    public const int PerClass = 2;
    public const int Gap = 0;

    public const byte LayoutSubOpcode = 1;
    public const byte StateSubOpcode = 2;
    public const int LayoutFixedBytes = 28;

    public enum Page : byte { Basic = 0, Style = 1, Mastery = 2, Foreign = 3 }

    public enum Side : byte { Any = 0, Left = 1, Right = 2 }

    public readonly record struct Entry(int SkillId, Page Page, int Style, int Requirement, Side Side, int CooldownKey);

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

    public int CooldownKey(int skillId) =>
        _byId.TryGetValue(skillId, out var entry) && entry.CooldownKey != Gap ? entry.CooldownKey : skillId;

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
        var shown = _entries.Where(filter).OrderBy(entry => entry.Requirement).ToList();
        if (shown.Count == 0) return;
        if (shown.TrueForAll(entry => entry.Side == Side.Any))
        {
            pages.Add((label, shown.ConvertAll(entry => entry.SkillId)));
            return;
        }

        var left = shown.FindAll(entry => entry.Side == Side.Left);
        var right = shown.FindAll(entry => entry.Side != Side.Left);
        var rows = new List<int>();
        for (int row = 0; row < System.Math.Max(left.Count, right.Count); row++)
        {
            rows.Add(row < left.Count ? left[row].SkillId : Gap);
            rows.Add(row < right.Count ? right[row].SkillId : Gap);
        }
        pages.Add((label, rows));
    }
}
