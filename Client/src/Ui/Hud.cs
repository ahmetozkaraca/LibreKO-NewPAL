using Godot;

namespace LibreKO;

internal static class HudStyle
{
    public static Label Label(int fontSize, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = new Label { HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", Colors.White);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 4);
        return l;
    }
}

public partial class StatBar : Control
{
    public enum RibbonKind { None, Upper, Lower, Plain }

    private const string ShaderName = "stat_bar";
    private const int SkewedStyle = 0;
    private const int RibbonStyle = 1;
    private const float EdgeDarkUpper = 0.45f;
    private const float EdgeDarkLower = 0.40f;
    private const float CoreBoostUpper = 0f;
    private const float CoreBoostOther = 0.08f;
    private const float BorderMargin = 3f;
    private static readonly Vector2[] UpperSilhouette = { new(0, 0), new(251, 0), new(273, 23), new(23, 24) };
    private static readonly Vector2[] LowerSilhouette = { new(13, 0), new(264, 1), new(245, 16), new(0, 15) };
    private static readonly StringName FillParam = "fill";
    private static readonly StringName FillColorParam = "fill_color";
    private static readonly StringName StyleParam = "style";
    private static readonly StringName BarSizeParam = "bar_size";
    private static readonly StringName EdgeDarkParam = "edge_dark";
    private static readonly StringName CoreBoostParam = "core_boost";
    private static readonly StringName[] CornerParams = { "s0", "s1", "s2", "s3" };
    private readonly Label _text;
    private readonly RibbonKind _ribbon;
    private readonly ShaderMaterial _material;
    private float _frac = -1f;
    private bool _hasValue;
    private int _cur, _max;
    private string? _fullText;

    public StatBar(Color fill, Vector2 size, RibbonKind ribbon = RibbonKind.None)
    {
        _ribbon = ribbon;
        CustomMinimumSize = size;

        _material = Shaders.Material(ShaderName);
        _material.SetShaderParameter(FillColorParam, fill);
        _material.SetShaderParameter(StyleParam, ribbon == RibbonKind.None ? SkewedStyle : RibbonStyle);
        _material.SetShaderParameter(EdgeDarkParam, ribbon == RibbonKind.Lower ? EdgeDarkLower : EdgeDarkUpper);
        _material.SetShaderParameter(CoreBoostParam, ribbon == RibbonKind.Upper ? CoreBoostUpper : CoreBoostOther);
        Material = _material;
        SetFraction(0f);

        _text = HudStyle.Label(_ribbon is RibbonKind.None or RibbonKind.Plain ? 11 : 10,
                               HorizontalAlignment.Center);
        _text.AddThemeColorOverride("font_color", new Color(0.85f, 0.86f, 0.84f, 0.94f));
        _text.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.045f, 0.05f, 0.82f));
        _text.AddThemeConstantOverride("outline_size",
            _ribbon is RibbonKind.None or RibbonKind.Plain ? 2 : 1);
        _text.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_text);
        Resized += OnResized;
        OnResized();
    }

    public void Set(int cur, int max)
    {
        if (_hasValue && cur == _cur && max == _max) return;
        _hasValue = true;
        _cur = cur;
        _max = max;
        _fullText = null;
        SetFraction(max > 0 ? Mathf.Clamp((float)cur / max, 0f, 1f) : 0f);
        _text.Text = $"{cur} / {max}";
    }

    public void SetFull(string text = "")
    {
        if (!_hasValue && _fullText == text) return;
        _hasValue = false;
        _fullText = text;
        SetFraction(1f);
        _text.Text = text;
    }

    private void SetFraction(float frac)
    {
        if (frac == _frac) return;
        _frac = frac;
        _material.SetShaderParameter(FillParam, frac);
    }

    private void OnResized()
    {
        _material.SetShaderParameter(BarSizeParam, Size);
        var silhouette = _ribbon switch
        {
            RibbonKind.Upper => UpperSilhouette,
            RibbonKind.Lower => LowerSilhouette,
            _ => new[] { Vector2.Zero, new Vector2(Size.X, 0f), Size, new Vector2(0f, Size.Y) },
        };
        for (int i = 0; i < CornerParams.Length; i++)
            _material.SetShaderParameter(CornerParams[i], silhouette[i]);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Size.X <= 0f || Size.Y <= 0f) return;
        var margin = new Vector2(BorderMargin, BorderMargin);
        DrawRect(new Rect2(-margin, Size + margin * 2f), Colors.White);
    }
}

public partial class LevelOrb : Control
{
    private readonly Label _level;
    private readonly Label _exp;
    private float _expFraction;

    public LevelOrb(float size)
    {
        CustomMinimumSize = new Vector2(size, size);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", -2);
        center.AddChild(vb);

        _level = HudStyle.Label(20, HorizontalAlignment.Center);
        _level.AddThemeConstantOverride("outline_size", 2);
        _exp = HudStyle.Label(11, HorizontalAlignment.Center);
        _exp.AddThemeColorOverride("font_color", new Color(0.83f, 0.82f, 0.78f));
        _exp.AddThemeConstantOverride("outline_size", 2);
        vb.AddChild(_level);
        vb.AddChild(_exp);
        _exp.Visible = Platform.PointerUi;
        Resized += QueueRedraw;
    }

    public void Set(int level, double expPercent)
    {
        _expFraction = Mathf.Clamp((float)(expPercent / 100.0), 0f, 1f);
        _level.Text = level.ToString();
        _exp.Text = $"{expPercent:0.000}%";
        QueueRedraw();
    }

    public override void _Draw()
    {
        float s = Mathf.Min(Size.X, Size.Y);
        if (s <= 0f) return;
        float half = s * 0.5f;
        float r = half - 1f;
        var c = new Vector2(Size.X * 0.5f, Size.Y * 0.5f);
        Vector2[] dia =
        {
            new(c.X, c.Y - r), new(c.X + r, c.Y), new(c.X, c.Y + r), new(c.X - r, c.Y),
        };
        DrawColoredPolygon(dia, new Color(0.115f, 0.120f, 0.125f, 0.97f));
        Vector2[] outline = { dia[0], dia[1], dia[2], dia[3], dia[0] };
        DrawPolyline(outline, new Color(0.025f, 0.027f, 0.030f, 0.98f), 3f, true);
        DrawPolyline(outline, new Color(0.24f, 0.22f, 0.17f, 0.92f), 1.25f, true);

        float innerR = r - 5f;
        Vector2[] inner =
        {
            new(c.X, c.Y - innerR), new(c.X + innerR, c.Y),
            new(c.X, c.Y + innerR), new(c.X - innerR, c.Y), new(c.X, c.Y - innerR),
        };
        DrawPolyline(inner, new Color(0.25f, 0.27f, 0.28f, 0.78f), 1f, true);

        DrawExpGauge(dia);
    }

    private void DrawExpGauge(Vector2[] diamond)
    {
        Vector2[] path = { diamond[2], diamond[3], diamond[0], diamond[1], diamond[2] };
        float remaining = _expFraction * 4f;
        var glow = new Color(0.86f, 0.64f, 0.22f, 0.18f);
        var gold = new Color(0.86f, 0.66f, 0.27f, 0.98f);
        var highlight = new Color(1.00f, 0.82f, 0.39f, 0.72f);

        for (int side = 0; side < 4 && remaining > 0f; side++)
        {
            float amount = Mathf.Min(remaining, 1f);
            Vector2 end = path[side].Lerp(path[side + 1], amount);
            DrawLine(path[side], end, glow, 4f, true);
            DrawLine(path[side], end, gold, 1.6f, true);
            DrawLine(path[side], end, highlight, 0.65f, true);
            remaining -= amount;
        }
    }
}

public partial class MapMarker : Control
{
    public MapMarker() => CustomMinimumSize = new Vector2(14, 18);

    public override void _Draw()
    {
        var gold = new Color("e0c25a");
        DrawCircle(new Vector2(7, 6), 6f, gold);
        DrawColoredPolygon(new Vector2[] { new(2, 8), new(12, 8), new(7, 17) }, gold);
        DrawCircle(new Vector2(7, 6), 2.4f, new Color("1b1f26"));
    }
}
