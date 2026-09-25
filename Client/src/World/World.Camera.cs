using Godot;

namespace LibreKO;

public partial class World
{
    private const float OrbitSens = 0.006f;
    private const float PadLookSpeed = 2.6f;
    private const float CamEdgeMargin = 2f;
    private Camera3D _camera = null!;

    private float _camYaw;
    private float _camPitch = CameraBoom.DefaultPitch;
    private float _camDist = CameraBoom.MaxDist;
    private bool _halfTurnActive;
    private float _halfTurnElapsed;
    private float _halfTurnStartYaw;
    private float _camDistClear = CameraBoom.MaxDist;
    private RayProbe? _cameraObstacleProbe;

    private void StartCameraHalfTurn()
    {
        if (_halfTurnActive)
            return;

        _halfTurnActive = true;
        _halfTurnElapsed = 0f;
        _halfTurnStartYaw = _camYaw;
    }

    private static bool EdgePanWindow => Config.WindowMode != Config.VideoMode.Windowed;

    private void CameraEdgePanTick(double delta)
    {
        if (!Config.CamEdgePan || _hudEditMode || !EdgePanWindow) return;

        var viewport = GetViewport();
        if (viewport == null || viewport.GuiGetHoveredControl() != null) return;

        float width = viewport.GetVisibleRect().Size.X;
        float x = viewport.GetMousePosition().X;
        float dir = x <= CamEdgeMargin ? -1f : x >= width - CamEdgeMargin ? 1f : 0f;
        if (dir == 0f) return;

        _halfTurnActive = false;
        _camYaw -= dir * Mathf.DegToRad(Config.CamEdgePanSpeed) * (float)delta;
    }

    private void CameraPadLookTick(double delta)
    {
        var look = KeyBinds.LookStick();
        if (look == Vector2.Zero) return;
        _halfTurnActive = false;
        _camYaw -= look.X * PadLookSpeed * (float)delta;
        _camPitch = Mathf.Clamp(_camPitch + look.Y * PadLookSpeed * (float)delta, CameraBoom.MinPitch, CameraBoom.MaxPitch);
    }

    private void UpdateCamera(double delta)
    {
        CameraEdgePanTick(delta);
        CameraPadLookTick(delta);

        if (_halfTurnActive)
        {
            _halfTurnElapsed += (float)delta;
            _camYaw = CameraBoom.HalfTurnYaw(_halfTurnStartYaw, _halfTurnElapsed,
                CameraBoom.HalfTurnDuration(Config.CamTurnSpeed), out bool done);
            if (done) _halfTurnActive = false;
        }

        var target = _self.Position + Vector3.Up * CameraBoom.AimHeightFor(_camDist);
        var dir = CameraBoom.Direction(_camYaw, _camPitch, _camDist);
        float clear = Mathf.Min(CameraBoom.TerrainClear(_grid, target, dir, _camDist), ObstacleClearDist(target, dir, _camDist));
        _camDistClear = CameraBoom.Settle(_camDistClear, clear, (float)delta);
        _camera.Position = CameraBoom.AboveTerrain(_grid, target + dir * _camDistClear);
        _camera.LookAt(target, Vector3.Up);
    }

    private void ApplyCameraRange()
    {
        if (_camera == null) return;
        _camera.Far = _terrain?.CameraFar ?? RenderRange.CameraFar(RenderRange.Terrain(Config.ViewDistance));
    }

    private float ObstacleClearDist(Vector3 target, Vector3 dir, float dist)
    {
        if (NoClip) return dist;
        var probe = _cameraObstacleProbe ??= RayProbe.Attach(this, WorldCollisionLayer, _selfBody);
        if (!probe.Cast(target, target + dir * dist, out var point, out _)) return dist;
        return CameraBoom.ObstacleClear(dist, target.DistanceTo(point));
    }
}
