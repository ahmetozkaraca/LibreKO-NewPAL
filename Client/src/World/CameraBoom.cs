using Godot;

namespace LibreKO;

public static class CameraBoom
{
    public const float MinDist = 1.5f;
    public const float MaxDist = 8.0f;
    public const float InfoMaxDist = 100.0f;
    public const float ZoomInFactor = 0.9f;
    public const float ZoomOutFactor = 1.12f;
    public const float DefaultPitch = 0.5f;
    public const float MinPitch = 0.20f;
    public const float MaxPitch = 1.45f;
    public const float AimHeight = 1.85f;
    public const float MinAimHeight = 0.9f;
    public const float NearPad = 0.7f;
    public const float ObstacleSlack = NearPad * 2f;
    public const int TerrainSteps = 10;
    public const float ReturnSpeed = 6f;
    public const float HalfTurnDegrees = 180f;
    public const float MinTurnSpeed = 1f;

    public static float Zoom(float distance, bool zoomIn, float maxDist) =>
        Mathf.Clamp(distance * (zoomIn ? ZoomInFactor : ZoomOutFactor), MinDist, maxDist);

    public static float AimHeightFor(float distance)
    {
        float t = Mathf.Clamp((distance - MinDist) / (MaxDist - MinDist), 0f, 1f);
        return Mathf.Lerp(MinAimHeight, AimHeight, t);
    }

    public static Vector3 Direction(float yaw, float pitch, float distance)
    {
        float horizontal = distance * Mathf.Cos(pitch);
        var boom = new Vector3(horizontal * Mathf.Sin(yaw), distance * Mathf.Sin(pitch), horizontal * Mathf.Cos(yaw));
        return boom.Normalized();
    }

    public static float HalfTurnDuration(float turnSpeedDegrees) =>
        HalfTurnDegrees / Mathf.Max(MinTurnSpeed, turnSpeedDegrees);

    public static float HalfTurnYaw(float startYaw, float elapsed, float duration, out bool done)
    {
        float t = Mathf.Clamp(elapsed / duration, 0f, 1f);
        done = t >= 1f;
        if (done) return startYaw - Mathf.Pi;
        return startYaw - Mathf.Pi * t * t * (3f - 2f * t);
    }

    public static float TerrainClear(TerrainGrid? grid, Vector3 target, Vector3 direction, float distance)
    {
        if (grid == null) return distance;
        for (int i = 1; i <= TerrainSteps; i++)
        {
            var p = target + direction * (distance * i / TerrainSteps);
            if (!grid.GroundY(p, out float ground)) continue;
            if (p.Y - ground >= NearPad) continue;
            return Mathf.Max(MinDist, distance * (i - 1) / TerrainSteps);
        }
        return distance;
    }

    public static float ObstacleClear(float distance, float atHit) =>
        distance - atHit < ObstacleSlack ? distance : Mathf.Max(MinDist, atHit);

    public static float Settle(float current, float clear, float delta) =>
        clear < current ? clear : Mathf.MoveToward(current, clear, ReturnSpeed * delta);

    public static Vector3 AboveTerrain(TerrainGrid? grid, Vector3 eye)
    {
        if (grid == null || !grid.GroundY(eye, out float ground)) return eye;
        float lift = ground - eye.Y + NearPad;
        return lift < 0f ? eye : new Vector3(eye.X, eye.Y + lift, eye.Z);
    }
}
