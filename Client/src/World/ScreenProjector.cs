using Godot;

namespace LibreKO;

public readonly struct ScreenProjector
{
    private const float NdcHalf = 0.5f;

    private readonly Transform3D _toView;
    private readonly Projection _projection;
    private readonly Vector2 _viewport;
    private readonly Vector3 _eye;
    private readonly Vector3 _forward;
    private readonly float _near;

    public ScreenProjector(Transform3D cameraTransform, Transform3D cameraGlobal, Projection projection,
        Vector2 viewport, float near)
    {
        _toView = cameraTransform.AffineInverse();
        _projection = projection;
        _viewport = viewport;
        _eye = cameraGlobal.Origin;
        _forward = -cameraGlobal.Basis.Z.Normalized();
        _near = near;
    }

    public Vector3 Eye => _eye;

    public bool IsBehind(Vector3 world) => _forward.Dot(world - _eye) < _near;

    public Vector2 Project(Vector3 world)
    {
        var view = _toView * world;
        var clip = _projection * new Vector4(view.X, view.Y, view.Z, 1f);
        return new Vector2(
            (clip.X / clip.W * NdcHalf + NdcHalf) * _viewport.X,
            (-clip.Y / clip.W * NdcHalf + NdcHalf) * _viewport.Y);
    }

    public bool MayCover(Vector3 center, float radius, Vector2 point, float margin)
    {
        var view = _toView * center;
        float depth = -view.Z;
        if (_projection.Z.W == 0f || depth - radius <= _near) return true;
        var screen = Project(center);
        float scale = radius / ((depth - radius) * depth);
        float reachX = Mathf.Abs(_projection.X.X) * _viewport.X * NdcHalf * scale * (depth + Mathf.Abs(view.X));
        float reachY = Mathf.Abs(_projection.Y.Y) * _viewport.Y * NdcHalf * scale * (depth + Mathf.Abs(view.Y));
        return Mathf.Abs(point.X - screen.X) <= reachX + margin
            && Mathf.Abs(point.Y - screen.Y) <= reachY + margin;
    }
}
