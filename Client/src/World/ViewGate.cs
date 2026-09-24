using Godot;

namespace LibreKO;

public sealed class ViewGate
{
    private readonly double _idleInterval;
    private Vector2 _point;
    private Transform3D _camera;
    private double _refreshedAt;
    private bool _primed;

    public ViewGate(double idleInterval) => _idleInterval = idleInterval;

    public bool ShouldRefresh(Vector2 point, Transform3D camera, double now)
    {
        if (_primed && point == _point && camera.IsEqualApprox(_camera) && now - _refreshedAt < _idleInterval)
            return false;
        _primed = true;
        _point = point;
        _camera = camera;
        _refreshedAt = now;
        return true;
    }

    public void Invalidate() => _primed = false;
}
