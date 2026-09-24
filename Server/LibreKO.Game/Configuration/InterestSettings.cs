using System.ComponentModel.DataAnnotations;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.Configuration;

public class InterestSettings
{
    public const int NoVisiblePlayerCap = 0;
    public const float MaxDistance = 1000f;
    public const float MinRateHz = 0.1f;
    public const float MaxRateHz = 100f;
    public const float MaxCapHysteresis = 4f;
    public const float MinSeconds = 0.1f;
    public const float MaxSeconds = 60f;

    public bool TieredMovement { get; set; }

    [Range(0, MaxDistance)]
    public float NearDistance { get; set; } = 40f;

    [Range(0, MaxDistance)]
    public float MidDistance { get; set; } = 90f;

    [Range(MinRateHz, MaxRateHz)]
    public float MidRateHz { get; set; } = 4f;

    [Range(MinRateHz, MaxRateHz)]
    public float FarRateHz { get; set; } = 1f;

    [Range(NoVisiblePlayerCap, VisibilityPacketWriter.RegionListMax)]
    public int VisiblePlayerCap { get; set; } = NoVisiblePlayerCap;

    [Range(1, MaxCapHysteresis)]
    public float CapHysteresis { get; set; } = 1.25f;

    [Range(MinSeconds, MaxSeconds)]
    public float CapRefreshSeconds { get; set; } = 1f;

    [Range(0, MaxSeconds)]
    public float RelationMemorySeconds { get; set; } = 3f;

    public bool BatchMovement { get; set; }
}
