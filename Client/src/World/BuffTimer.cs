using System;

namespace LibreKO;

public static class BuffTimer
{
    public const int SecondsPerMinute = 60;
    public const double ExpiringSeconds = 5;

    public static int Key(double left) => left >= SecondsPerMinute
        ? -(int)Math.Round(left / SecondsPerMinute, MidpointRounding.AwayFromZero)
        : (int)Math.Round(left, MidpointRounding.AwayFromZero);

    public static string Text(int key) => key < 0 ? $"{-key}M" : $"{key}S";

    public static bool Expiring(double left) => left <= ExpiringSeconds;
}
