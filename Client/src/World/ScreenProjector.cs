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
    private readonly Vector4 _clipX;
    private readonly Vector4 _clipY;
    private readonly Vector4 _clipW;

    public ScreenProjector(Transform3D cameraTransform, Transform3D cameraGlobal, Projection projection,
        Vector2 viewport, float near)
    {
        _toView = cameraTransform.AffineInverse();
        _projection = projection;
        _viewport = viewport;
        _eye = cameraGlobal.Origin;
        _forward = -cameraGlobal.Basis.Z.Normalized();
        _near = near;
        var combined = projection * new Projection(_toView);
        _clipX = new Vector4(combined.X.X, combined.Y.X, combined.Z.X, combined.W.X);
        _clipY = new Vector4(combined.X.Y, combined.Y.Y, combined.Z.Y, combined.W.Y);
        _clipW = new Vector4(combined.X.W, combined.Y.W, combined.Z.W, combined.W.W);
    }

    public Vector3 Eye => _eye;

    private float Depth(Vector3 world) => _forward.Dot(world - _eye);

    public bool IsBehind(Vector3 world) => Depth(world) < _near;

    public Vector2 Project(Vector3 world)
    {
        float w = Row(_clipW, world);
        return new Vector2(
            (Row(_clipX, world) / w * NdcHalf + NdcHalf) * _viewport.X,
            (-Row(_clipY, world) / w * NdcHalf + NdcHalf) * _viewport.Y);
    }

    private static float Row(Vector4 row, Vector3 p) => row.X * p.X + row.Y * p.Y + row.Z * p.Z + row.W;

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
