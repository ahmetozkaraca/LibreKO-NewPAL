using Godot;

namespace LibreKO;

public static class ScreenBounds
{
    public const float Margin = 8f;

    public static Vector2 ClampToViewport(Vector2 position, Vector2 size, Vector2 viewport, float margin = Margin) =>
        new(
            Mathf.Clamp(position.X, margin, Mathf.Max(margin, viewport.X - size.X - margin)),
            Mathf.Clamp(position.Y, margin, Mathf.Max(margin, viewport.Y - size.Y - margin)));
}
