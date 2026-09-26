using LibreKO.Common.Enums;

namespace LibreKO.Game.World;

public class ObjectEvent
{
    public const byte Alive = 1;

    public int Belong { get; set; }
    public short Index { get; set; }
    public short Type { get; set; }
    public short ControlNpcId { get; set; }
    public short Status { get; set; }
    public float PosX { get; set; }
    public float PosY { get; set; }
    public float PosZ { get; set; }
    public byte Life { get; set; }
}

public class WarpInfo
{
    public const short NoInstance = 0;

    public short WarpId { get; set; }
    public short Group { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Announce { get; set; } = string.Empty;
    public uint Fee { get; set; }
    public short Zone { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public float Radius { get; set; }
    public short Nation { get; set; }
    public byte MinLevel { get; set; }
    public byte MaxLevel { get; set; } = byte.MaxValue;
    public short InstanceSet { get; set; } = NoInstance;

    public bool OpensInstance => InstanceSet != NoInstance;

    public bool Serves(AccountNation nation) => TravelLimits.Serves(Nation, nation);

    public ZoneEntryResult Admit(UserSession session) => TravelLimits.Check(session, Nation, MinLevel, MaxLevel);
}

public class ZonePortal
{
    public int Event { get; set; }
    public string Name { get; set; } = string.Empty;
    public short Zone { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public short Nation { get; set; }
    public byte MinLevel { get; set; }
    public byte MaxLevel { get; set; } = byte.MaxValue;

    public ZoneEntryResult Admit(UserSession session) => TravelLimits.Check(session, Nation, MinLevel, MaxLevel);
}

public class ZoneSafeArea
{
    public float X { get; set; }
    public float Z { get; set; }
    public float Radius { get; set; }
    public short Nation { get; set; }

    public bool Contains(float x, float z) => ZoneMap.InCircle(X, Z, Radius, x, z);
}

public class ZoneArena
{
    public byte Kind { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public float Radius { get; set; }
    public float ExitX { get; set; }
    public float ExitZ { get; set; }

    public bool Contains(float x, float z) => ZoneMap.InCircle(X, Z, Radius, x, z);
}

public static class TravelLimits
{
    public static bool Serves(short limit, AccountNation nation)
        => limit == (short)EntityNation.All || limit == (short)nation;

    public static ZoneEntryResult Check(UserSession session, short nation, byte minLevel, byte maxLevel)
    {
        if (session.IsGM)
            return ZoneEntryResult.Allowed;

        if (!Serves(nation, session.Nation))
            return ZoneEntryResult.NotQualified;

        if (session.Level < minLevel)
            return ZoneEntryResult.LevelTooLow;

        return session.Level > maxLevel ? ZoneEntryResult.LevelTooHigh : ZoneEntryResult.Allowed;
    }
}
