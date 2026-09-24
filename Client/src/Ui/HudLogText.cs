using Godot;

namespace LibreKO;

public sealed partial class HudLogText : RichTextLabel
{
    private const float ScrollbarWidth = 6f;
    private const float ScrollbarTopInset = 5f;
    private const float ScrollbarBottomInset = 22f;
    public bool ScrollbarOnLeft { get; init; }
    private bool? _wasScrollable;
    private LogBuffer? _log;

    public int LineCapacity { init => _log = new LogBuffer(value); }

    public override void _Ready()
    {
        LayoutDirection = Control.LayoutDirectionEnum.Ltr;
        TextDirection = Control.TextDirection.Ltr;
        StyleTextPadding();
        StyleScrollbar();
        ConstrainScrollbar();
        RefreshScrollbarThumb();

        VScrollBar bar = GetVScrollBar();
        Resized += ConstrainScrollbar;
        bar.Changed += RefreshScrollbarThumb;
        var deferred = (uint)ConnectFlags.Deferred;
        bar.Connect(CanvasItem.SignalName.VisibilityChanged, Callable.From(ConstrainScrollbar), deferred);
        bar.Connect(CanvasItem.SignalName.ItemRectChanged, Callable.From(ConstrainScrollbar), deferred);
        SetProcess(_log is { Dirty: true });
    }

    public void AddLine(string bbcode)
    {
        _log?.Add(bbcode);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        SetProcess(false);
        if (_log is not { Dirty: true } log || !IsVisibleInTree()) return;

        var update = log.TakeUpdate();
        if (update.Rebuild != null)
        {
            Text = update.Rebuild;
            return;
        }
        for (int i = 0; i < update.RemoveParagraphs; i++)
            RemoveParagraph(0, true);
        AppendText(update.Append);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged && _log is { Dirty: true } && IsVisibleInTree())
            SetProcess(true);
    }

    private void RefreshScrollbarThumb()
    {
        VScrollBar bar = GetVScrollBar();
        bool scrollable = bar.MaxValue > bar.Page + 0.5;
        if (_wasScrollable == scrollable) return;
        _wasScrollable = scrollable;
        StyleScrollbarThumb(scrollable);
    }

    private void StyleScrollbar()
    {
        VScrollBar bar = GetVScrollBar();
        bar.Show();

        bar.AddThemeStyleboxOverride("scroll", Fill(new Color(0.018f, 0.020f, 0.025f, 0.72f), 3));
        StyleScrollbarThumb(false);
    }

    private void StyleScrollbarThumb(bool scrollable)
    {
        VScrollBar bar = GetVScrollBar();
        if (!scrollable)
        {
            var clear = Fill(new Color(0, 0, 0, 0), 2);
            bar.AddThemeStyleboxOverride("grabber", clear);
            bar.AddThemeStyleboxOverride("grabber_highlight", clear);
            bar.AddThemeStyleboxOverride("grabber_pressed", clear);
            return;
        }

        bar.AddThemeStyleboxOverride("grabber", Fill(new Color("#b8793f"), 2));
        bar.AddThemeStyleboxOverride("grabber_highlight", Fill(new Color("#dfa35d"), 2));
        bar.AddThemeStyleboxOverride("grabber_pressed", Fill(new Color("#f0bd76"), 2));
    }

    private static StyleBoxFlat Fill(Color color, int radius)
    {
        var style = new StyleBoxFlat { BgColor = color };
        style.SetCornerRadiusAll(radius);
        style.ContentMarginLeft = style.ContentMarginRight = 1;
        return style;
    }

    private void StyleTextPadding()
    {
        var content = new StyleBoxFlat { BgColor = Colors.Transparent };
        content.ContentMarginTop = 3;
        content.ContentMarginBottom = 4;
        content.ContentMarginLeft = ScrollbarOnLeft ? 12 : 5;
        content.ContentMarginRight = ScrollbarOnLeft ? 5 : 12;
        AddThemeStyleboxOverride("normal", content);
    }

    private void ConstrainScrollbar()
    {
        VScrollBar bar = GetVScrollBar();
        var position = new Vector2(
            ScrollbarOnLeft ? 2f : Mathf.Max(0f, Size.X - ScrollbarWidth - 2f),
            ScrollbarTopInset);
        var size = new Vector2(
            ScrollbarWidth,
            Mathf.Max(0f, Size.Y - ScrollbarTopInset - ScrollbarBottomInset));
        if (bar.Visible && bar.Position == position && bar.Size == size) return;

        bar.Show();
        bar.SetAnchorsPreset(LayoutPreset.TopLeft);
        bar.CustomMinimumSize = new Vector2(ScrollbarWidth, 0);
        bar.Position = position;
        bar.Size = size;
    }
}
