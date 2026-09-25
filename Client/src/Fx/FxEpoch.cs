namespace LibreKO;

public static class FxEpoch
{
    public static bool Due(double now, double epoch, double span) => now - epoch >= span;
}
