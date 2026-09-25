using System.ComponentModel.DataAnnotations;

namespace LibreKO.Game.Configuration;

public enum PhantomTransport : byte
{
    Counted,
    Framed,
    Encrypted,
}

public sealed class PhantomSettings
{
    public const int NpcIdFloor = 10001;
    public const int MaxPhantoms = 2000;
    public const int NoViewing = 0;
    public const int MaxSkillMix = 16;
    public const double MinCastSeconds = 0.2;
    public const double MaxCastSeconds = 60;

    public bool Enabled { get; set; }

    [Range(1, MaxPhantoms)]
    public int MaxCount { get; set; } = 500;

    [Range(1, NpcIdFloor - 1)]
    public int FirstId { get; set; } = 8000;

    [Range(5, 200)]
    public float Radius { get; set; } = 30f;

    [Range(1, 20)]
    public int MoveHz { get; set; } = 10;

    [Range(MinCastSeconds, MaxCastSeconds)]
    public double CastSeconds { get; set; } = 4;

    [Range(0, 30)]
    public double PauseSeconds { get; set; } = 3;

    public PhantomTransport Transport { get; set; } = PhantomTransport.Counted;

    [Range(NoViewing, InterestSettings.MaxVisiblePlayerCap)]
    public int ViewerCap { get; set; } = NoViewing;

    [Range(1, MaxSkillMix)]
    public int SkillMix { get; set; } = 6;

    public HeadlessCrowdSettings Headless { get; set; } = new();

    public bool FitsBelowNpcIds => FirstId + MaxCount <= NpcIdFloor;
}

public sealed class HeadlessCrowdSettings
{
    public const int NoCrowd = 0;

    [Range(NoCrowd, PhantomSettings.MaxPhantoms)]
    public int Count { get; set; } = NoCrowd;

    [Range(0, 600)]
    public double DelaySeconds { get; set; } = 20;

    public byte Zone { get; set; } = 21;

    public float X { get; set; } = 400f;

    public float Z { get; set; } = 300f;

    public byte Nation { get; set; } = 1;

    public byte Race { get; set; } = 1;

    public short Class { get; set; } = 104;

    public byte Level { get; set; } = 60;

    public byte Stat { get; set; } = 90;

    public int RightHand { get; set; }
}
