namespace LibreKO.Game.World;

public static class ZoneSafetyAreas
{
    public static bool IsInOwnSafetyArea(UserSession session)
        => session.SafeArea is { } area && TravelLimits.Serves(area.Nation, session.Nation);

    public static bool IsInEnemySafetyArea(UserSession session)
        => session.SafeArea is { } area && area.Nation != (short)session.Nation;
}
