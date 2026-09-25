using System.Threading;

namespace LibreKO;

public static class CrowdStats
{
    private static int _nearbyPlayers;
    private static int _detailedCharacters;
    private static int _crowdCharacters;
    private static int _liveEffects;

    public static int NearbyPlayers { get => Volatile.Read(ref _nearbyPlayers); set => Volatile.Write(ref _nearbyPlayers, value); }
    public static int DetailedCharacters { get => Volatile.Read(ref _detailedCharacters); set => Volatile.Write(ref _detailedCharacters, value); }
    public static int CrowdCharacters { get => Volatile.Read(ref _crowdCharacters); set => Volatile.Write(ref _crowdCharacters, value); }
    public static int LiveEffects { get => Volatile.Read(ref _liveEffects); set => Volatile.Write(ref _liveEffects, value); }
}
