using System.Collections.Generic;

namespace LibreKO.Domain;

public sealed class PlayStyles
{
    public const int PerClass = 2;
    public const int MasteryLevel = 60;

    public const byte LayoutSubOpcode = 1;
    public const byte StateSubOpcode = 2;
    public const int LayoutEntryBytes = 7;
    public const int StateEntryBytes = 18;

    public enum Page : byte { Basic = 0, Style = 1, Mastery = 2 }

    public readonly record struct Entry(int SkillId, Page Page, int Style, int Requirement);

    public readonly record struct Progress(int Style, int Level, long Experience, long Required)
    {
        public float Fraction => Required <= 0 ? 0f : (float)System.Math.Clamp((double)Experience / Required, 0, 1);
    }

    private readonly List<Entry> _entries = new();
    private readonly List<Progress> _styles = new();
    private readonly Dictionary<int, Entry> _byId = new();

    public bool HasLayout => _entries.Count > 0;
    public int ActiveStyle { get; private set; }
    public IReadOnlyList<Progress> Styles => _styles;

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

    public bool ApplyState(int activeStyle, IEnumerable<Progress> styles)
    {
        bool changed = activeStyle != ActiveStyle;
        ActiveStyle = activeStyle;
        _styles.Clear();
        _styles.AddRange(styles);
        return changed;
    }

    public bool TryGet(int skillId, out Entry entry) => _byId.TryGetValue(skillId, out entry);

    public int LevelOf(int style)
    {
        foreach (var progress in _styles)
            if (progress.Style == style) return progress.Level;
        return 0;
    }

    public bool IsLearned(Entry entry, int characterLevel, bool mastered) => entry.Page switch
    {
        Page.Basic => characterLevel >= entry.Requirement,
        Page.Style => LevelOf(entry.Style) >= entry.Requirement,
        Page.Mastery => mastered && characterLevel >= MasteryLevel + entry.Requirement,
        _ => false,
    };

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
        var ids = new List<int>();
        foreach (var entry in _entries)
            if (filter(entry)) ids.Add(entry.SkillId);
        if (ids.Count > 0) pages.Add((label, ids));
    }
}
