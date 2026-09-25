using System.ComponentModel.DataAnnotations;
using LibreKO.Common.Infrastructure.Network;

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
    public const int MaxVisiblePlayerCap = 2000;
    public const float EveryUpdateRate = 0f;
    public const float MaxRankBoost = 10f;
    public const int NoByteBudget = 0;
    public const int MaxBytesPerSecond = 10_000_000;
    public const int NeverDrop = 0;
    public const float UnlimitedNotices = 0f;
    public const int MaxNoticeBurst = 100;

    public bool TieredMovement { get; set; }

    [Range(0, MaxDistance)]
    public float NearDistance { get; set; } = 40f;

    [Range(0, MaxDistance)]
    public float MidDistance { get; set; } = 90f;

    [Range(0, MaxRateHz)]
    public float NearRateHz { get; set; } = EveryUpdateRate;

    [Range(MinRateHz, MaxRateHz)]
    public float MidRateHz { get; set; } = 4f;

    [Range(MinRateHz, MaxRateHz)]
    public float FarRateHz { get; set; } = 1f;

    [Range(NoVisiblePlayerCap, MaxVisiblePlayerCap)]
    public int VisiblePlayerCap { get; set; } = NoVisiblePlayerCap;

    [Range(NoVisiblePlayerCap, MaxVisiblePlayerCap)]
    public int AnnouncedCapLimit { get; set; } = NoVisiblePlayerCap;

    [Range(1, MaxRankBoost)]
    public float ClanRankBoost { get; set; } = 1f;

    [Range(0, MaxDistance)]
    public float CastingDistance { get; set; }

    public bool BatchEffects { get; set; }

    [Range(NoByteBudget, MaxBytesPerSecond)]
    public int EffectBytesPerSecond { get; set; } = NoByteBudget;

    [Range(NeverDrop, PacketSendQueue.Capacity)]
    public int DroppableQueueLimit { get; set; } = NeverDrop;

    [Range(UnlimitedNotices, MaxRateHz)]
    public float ZoneDeathNoticesPerSecond { get; set; } = UnlimitedNotices;

    [Range(1, MaxNoticeBurst)]
    public int ZoneDeathNoticeBurst { get; set; } = 1;

    [Range(1, MaxCapHysteresis)]
    public float CapHysteresis { get; set; } = 1.25f;

    [Range(MinSeconds, MaxSeconds)]
    public float CapRefreshSeconds { get; set; } = 1f;

    [Range(0, MaxSeconds)]
    public float RelationMemorySeconds { get; set; } = 3f;

    public bool BatchMovement { get; set; }
}
