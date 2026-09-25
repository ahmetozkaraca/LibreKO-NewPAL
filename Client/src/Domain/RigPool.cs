namespace LibreKO.Domain;

public static class RigPool
{
    public static bool Reusable(double shelvedAt, double now, double quarantineSeconds) =>
        now - shelvedAt >= quarantineSeconds;
}
