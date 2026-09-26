namespace LibreKO;

public static class DayClock
{
    public const float SecondsPerHour = 3600f;
    public const float CycleHours = 4f;
    public const float CycleSeconds = CycleHours * SecondsPerHour;
    public const int MinutesPerHour = 60;
    public const int HoursPerDay = 24;
    public const int MinutesPerDay = HoursPerDay * MinutesPerHour;
    public const float NightEnds = 4f / HoursPerDay;
    public const float DayStarts = 6f / HoursPerDay;
    public const float DayEnds = 21f / HoursPerDay;
    public const float Noon = 0.5f;
    public const int WireRain = 2;
    public const int WireSnow = 3;
    public const int WireLeaves = 4;
    public const int WireLeafRain = 5;

    public static float Advance(float dayFrac, double delta)
    {
        float next = dayFrac + (float)delta / CycleSeconds;
        return next - System.MathF.Floor(next);
    }

    public static float FromServer(int hour, int minute) => (hour * MinutesPerHour + minute) / (float)MinutesPerDay;

    public static int MinuteOfDay(float dayFrac) =>
        ((int)(dayFrac * MinutesPerDay) % MinutesPerDay + MinutesPerDay) % MinutesPerDay;

    public static bool IsDay(float dayFrac) => dayFrac >= DayStarts && dayFrac < DayEnds;

    public static string TimeText(int minuteOfDay) =>
        $"{minuteOfDay / MinutesPerHour:00}:{minuteOfDay % MinutesPerHour:00}";

    public static string WeatherText(Weather weather) => weather switch
    {
        Weather.Rainy => "Rain",
        Weather.Snow => "Snow",
        Weather.Windy => "Windy",
        _ => "Clear",
    };

    public static Weather FromWire(int type) => type switch
    {
        WireRain or WireLeafRain => Weather.Rainy,
        WireSnow => Weather.Snow,
        WireLeaves => Weather.Windy,
        _ => Weather.Sunny,
    };
}
