using System.Collections.Generic;
using System.Linq;

namespace LibreKO.Domain;

public sealed class PlayStyles
{
    public const int PerClass = 2;
    public const int Gap = 0;

    public const byte LayoutSubOpcode = 1;
    public const byte StateSubOpcode = 2;
    public const byte OpeningSubOpcode = 3;
    public const byte RiposteSubOpcode = 4;
    public const byte CooldownResetSubOpcode = 5;
    public const byte SanctuarySubOpcode = 6;
    public const byte FieldSubOpcode = 7;
    public const int LayoutFixedBytes = 41;
    public const int StateBytes = 3;
    public const int SanctuaryBytes = 14;
    public const int FieldBytes = 16;
    public const int NoSkill = 0;
    public const int NoRecovery = 0;
    private const double TenthsPerSecond = 10.0;

    public enum Page : byte { Basic = 0, Style = 1, Mastery = 2, Foreign = 3 }

    public enum Side : byte { Any = 0, Left = 1, Right = 2 }

    public enum StanceNeed : byte { Any = 0, Dagger = 1, Bow = 2, Shield = 3 }

    [System.Flags]
    public enum Stance : byte { None = 0, Dagger = 1, Bow = 2, Shield = 4 }

    public readonly record struct Entry(
        int SkillId, Page Page, int Style, int Requirement, Side Side, int CooldownKey, StanceNeed Need = StanceNeed.Any,
        int RecoveryKey = NoRecovery, int Recovery = NoRecovery, bool Auto = false);

    public readonly record struct Lock(int Key, double Seconds);

    private readonly List<Entry> _entries = new();
    private readonly Dictionary<int, Entry> _byId = new();

    public bool HasLayout => _entries.Count > 0;
    public int ActiveStyle { get; private set; }
    public byte UsableStyles { get; private set; }
    public Stance HeldStance { get; private set; }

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

    public bool ApplyState(int activeStyle, byte usableStyles, Stance stance = Stance.None)
    {
        bool changed = activeStyle != ActiveStyle;
        ActiveStyle = activeStyle;
        UsableStyles = usableStyles;
        HeldStance = stance;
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
        if (!Allows(HeldStance, entry.Need)) return false;
        if (entry.Page != Page.Style) return true;
        int slot = SlotOf(entry.Style);
        return slot >= 0 && (UsableStyles & (1 << slot)) != 0;
    }

    public static bool Allows(Stance held, StanceNeed need) => need switch
    {
        StanceNeed.Dagger => (held & Stance.Dagger) != 0,
        StanceNeed.Bow => (held & Stance.Bow) != 0,
        StanceNeed.Shield => (held & Stance.Shield) != 0,
        _ => true,
    };

    public static string StanceName(StanceNeed need) => need switch
    {
        StanceNeed.Dagger => "Dagger",
        StanceNeed.Bow => "Bow",
        StanceNeed.Shield => "Raised shield",
        _ => "",
    };

    public static string OpeningText(int conditions) => conditions > 1 ? $"Opening x{conditions}" : "Opening";

    public int CooldownKey(int skillId) =>
        _byId.TryGetValue(skillId, out var entry) && entry.CooldownKey != Gap ? entry.CooldownKey : skillId;

    public Lock? RecoveryOf(int skillId) =>
        _byId.TryGetValue(skillId, out var entry) && entry.Recovery > NoRecovery
            ? new Lock(entry.RecoveryKey, entry.Recovery / TenthsPerSecond)
            : null;

    public int AutoSkill(int characterLevel)
    {
        int best = NoSkill;
        int bestRequirement = -1;
        foreach (var entry in _entries)
        {
            if (!entry.Auto || entry.Page == Page.Foreign || !IsUnlocked(entry, characterLevel, mastered: false)) continue;
            if (entry.Requirement <= bestRequirement) continue;
            best = entry.SkillId;
            bestRequirement = entry.Requirement;
        }
        return best;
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
        4 => "Utility",
        5 => "Fire",
        6 => "Magic",
        7 => "Healing",
        8 => "Blessing",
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
