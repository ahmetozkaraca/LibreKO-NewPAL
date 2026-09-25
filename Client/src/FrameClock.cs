using Godot;

namespace LibreKO;

public static class FrameClock
{
    private static double _frame = double.NaN;

    public static double Now => double.IsNaN(_frame) ? Live : _frame;

    public static double Live => Time.GetTicksMsec() / TimeUnits.MsPerSecond;

    public static void Pin(double now) => _frame = now;

    public static void Release() => _frame = double.NaN;
}
