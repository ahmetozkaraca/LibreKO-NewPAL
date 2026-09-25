using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public sealed class ZoneNoticeLimiter(IOptions<GameServerSettings> settings, TimeProvider time)
{
    private readonly Lock _sync = new();
    private readonly Dictionary<byte, TokenBucket> _zones = [];

    public bool TryTake(byte zoneId)
    {
        var interest = settings.Value.Interest;
        if (interest.ZoneDeathNoticesPerSecond <= InterestSettings.UnlimitedNotices)
            return true;

        var now = time.GetTimestamp();
        using var scope = _sync.EnterScope();
        if (!_zones.TryGetValue(zoneId, out var bucket))
        {
            bucket = new TokenBucket(new TokenRate(interest.ZoneDeathNoticeBurst, interest.ZoneDeathNoticesPerSecond), now);
            _zones[zoneId] = bucket;
        }

        return bucket.TryTake(now, time);
    }
}
