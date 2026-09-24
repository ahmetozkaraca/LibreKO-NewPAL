using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World
{
    private readonly Dictionary<int, int> _hotPageByStyle = new();
    private int _hotPageStyle;
    private VBoxContainer? _styleBlock;

    private void PlayStyleInit()
    {
        _hotPageStyle = Net.I.PlayStyles.ActiveStyle;
        Net.I.PlayStyleLayoutEvent += OnPlayStyleLayout;
        Net.I.PlayStyleStateEvent += OnPlayStyleState;
    }

    private void PlayStyleDispose()
    {
        Net.I.PlayStyleLayoutEvent -= OnPlayStyleLayout;
        Net.I.PlayStyleStateEvent -= OnPlayStyleState;
    }

    private void OnPlayStyleLayout() => RebuildSkillWindow();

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

    private void BuildStyleBlock(VBoxContainer root)
    {
        root.AddChild(UiTheme.SectionTitle("Play Styles"));
        _styleBlock = new VBoxContainer();
        _styleBlock.AddThemeConstantOverride("separation", 3);
        root.AddChild(_styleBlock);
        root.AddChild(new HSeparator());
        RefreshStyleBlock();
    }

    private void RefreshStyleBlock()
    {
        if (_styleBlock == null || !IsInstanceValid(_styleBlock)) return;
        foreach (var child in _styleBlock.GetChildren())
        {
            _styleBlock.RemoveChild(child);
            child.QueueFree();
        }

        var styles = Net.I.PlayStyles;
        foreach (var progress in styles.Styles)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            var name = HudStyle.Label(13);
            name.Text = progress.Style == styles.ActiveStyle
                ? $"{PlayStyles.StyleName(progress.Style)} (in hand)"
                : PlayStyles.StyleName(progress.Style);
            name.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(name);
            var level = HudStyle.Label(13, HorizontalAlignment.Right);
            level.Text = $"Lv {progress.Level}";
            level.CustomMinimumSize = new Vector2(48, 0);
            row.AddChild(level);
            var bar = new ProgressBar
            {
                MinValue = 0, MaxValue = 1, Step = 0.001, Value = progress.Fraction,
                ShowPercentage = false, CustomMinimumSize = new Vector2(110, 12),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            row.AddChild(bar);
            _styleBlock.AddChild(row);
        }
    }
}
