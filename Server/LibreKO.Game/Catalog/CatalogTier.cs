namespace LibreKO.Game.Catalog;

public static class CatalogTier
{
    public const byte None = 0;
    public const byte Highest = 6;

    private static readonly byte[] RequiredLevels = [0, 1, 10, 25, 40, 55, 65];

    public static bool IsValid(byte tier) => tier <= Highest;

    public static byte RequiredLevel(byte tier) => IsValid(tier) ? RequiredLevels[tier] : byte.MaxValue;
}
