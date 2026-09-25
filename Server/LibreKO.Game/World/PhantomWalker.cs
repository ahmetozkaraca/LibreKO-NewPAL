namespace LibreKO.Game.World;

public readonly record struct PhantomStep(float X, float Z, bool Arrived);

public static class PhantomWalker
{
    private const float FullSpeedPercent = 100f;

    public static float Pace(byte speedAmount) => speedAmount / FullSpeedPercent;

    public static PhantomStep Step(float x, float z, float targetX, float targetZ, float maxStep)
    {
        float dx = targetX - x, dz = targetZ - z;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance <= maxStep) return new PhantomStep(targetX, targetZ, true);
        float scale = maxStep / distance;
        return new PhantomStep(x + dx * scale, z + dz * scale, false);
    }

    public static (float X, float Z) PointAround(float centerX, float centerZ, float radius, Random random)
    {
        float angle = random.NextSingle() * MathF.Tau;
        float reach = radius * MathF.Sqrt(random.NextSingle());
        return (centerX + MathF.Cos(angle) * reach, centerZ + MathF.Sin(angle) * reach);
    }

    public static IEnumerable<int> FreeIds(int firstId, int maxCount, Func<int, bool> taken)
    {
        for (int id = firstId; id < firstId + maxCount; id++)
            if (!taken(id))
                yield return id;
    }
}
