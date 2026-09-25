using Godot;

namespace LibreKO;

public static class TerrainPick
{
    public const float MaxRayDistance = 1200f;
    public const float RayStep = 4f;
    public const int BisectSteps = 12;
    public const float MinVerticalRay = 0.0001f;

    public static bool OnFlatGround(Vector3 from, Vector3 direction, float groundY, out Vector3 hit)
    {
        hit = Vector3.Zero;
        if (Mathf.Abs(direction.Y) < MinVerticalRay) return false;
        float distance = (groundY - from.Y) / direction.Y;
        if (distance <= 0) return false;
        hit = from + direction * distance;
        return true;
    }

    public static bool March(TerrainGrid grid, Vector3 from, Vector3 direction, out Vector3 hit)
    {
        hit = Vector3.Zero;
        float previousDistance = 0f;
        float previousHeight = grid.HeightAbove(from);
        for (float distance = RayStep; distance <= MaxRayDistance; distance += RayStep)
        {
            float height = grid.HeightAbove(from + direction * distance);
            if (!float.IsFinite(height)) continue;
            if (height <= 0f && previousHeight > 0f)
            {
                float low = previousDistance;
                float high = distance;
                for (int i = 0; i < BisectSteps; i++)
                {
                    float middle = (low + high) * 0.5f;
                    if (grid.HeightAbove(from + direction * middle) > 0f) low = middle;
                    else high = middle;
                }
                hit = from + direction * high;
                return true;
            }
            previousDistance = distance;
            previousHeight = height;
        }
        return false;
    }
}
