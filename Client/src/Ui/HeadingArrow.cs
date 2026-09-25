using Godot;

namespace LibreKO;

public partial class HeadingArrow : Control
{
    private readonly float _tip;
    private readonly float _wing;
    private readonly float _notch;
    private readonly float _outlineWidth;
    private readonly Color _outline;
    private Vector2 _at = new(float.NaN, float.NaN);
    private float _rotation = float.NaN;

    public HeadingArrow(float tip, float wing, float notch, float outlineWidth, float outlineAlpha)
    {
        _tip = tip;
        _wing = wing;
        _notch = notch;
        _outlineWidth = outlineWidth;
        _outline = new Color(0f, 0f, 0f, outlineAlpha);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Point(Vector2 at, float headingDeg)
    {
        float rotation = Mathf.DegToRad(headingDeg);
        if (at == _at && rotation == _rotation) return;
        _at = at;
        _rotation = rotation;
        Position = at;
        Rotation = rotation;
    }

    public override void _Draw()
    {
        var tip = new Vector2(0f, -_tip);
        var left = new Vector2(-_wing, _wing);
        var right = new Vector2(_wing, _wing);
        var notch = new Vector2(0f, _notch);
        DrawColoredPolygon(new[] { tip, left, notch }, UiTheme.Self);
        DrawColoredPolygon(new[] { tip, notch, right }, UiTheme.Self.Darkened(0.18f));
        DrawPolyline(new[] { tip, left, notch, right, tip }, _outline, _outlineWidth, true);
    }
}
