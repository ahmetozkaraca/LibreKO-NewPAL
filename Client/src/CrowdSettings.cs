using System;

namespace LibreKO;

public enum FxQuality { Full, Reduced, Minimal, Off }

public enum ShadowCasters { Off, Self, Party, All }

public static class CrowdSettings
{
    public const int MaxVisiblePlayersMin = 50;
    public const int MaxVisiblePlayersMax = 2000;
    public const int DetailedCharactersMin = 5;
    public const int DetailedCharactersMax = 150;
    public const float CharacterDistanceMin = 60f;
    public const float CharacterDistanceMax = 400f;
    public const float ParticleDensityMin = 0.1f;
    public const float ParticleDensityMax = 1f;
    public const float NameplateDistanceMin = 10f;
    public const float NameplateDistanceMax = 120f;
    public const int SimulatedCapesMax = 30;
    public const float DefaultNameplateDistance = 40f;

    public static int MaxVisiblePlayers { get; private set; } = 500;
    public static int DetailedCharacters { get; private set; } = 40;
    public static float CharacterDistance { get; private set; } = 160f;
    public static ShadowCasters CharacterShadows { get; private set; } = ShadowCasters.Self;
    public static FxQuality SelfFx { get; private set; } = FxQuality.Full;
    public static FxQuality PartyFx { get; private set; } = FxQuality.Full;
    public static FxQuality AllyFx { get; private set; } = FxQuality.Full;
    public static FxQuality EnemyFx { get; private set; } = FxQuality.Full;
    public static float ParticleDensity { get; private set; } = 1f;
    public static float NameplateDistance { get; private set; } = DefaultNameplateDistance;
    public static bool ShowOwnName { get; private set; } = true;
    public static bool ShowPlayerNames { get; private set; } = true;
    public static bool ShowNpcNames { get; private set; } = true;
    public static bool ShowMonsterNames { get; private set; } = true;
    public static int SimulatedCapes { get; private set; } = 10;

    public static event Action? Changed;

    public static CrowdOptions Clamp(CrowdOptions o) => o with
    {
        MaxVisiblePlayers = Math.Clamp(o.MaxVisiblePlayers, MaxVisiblePlayersMin, MaxVisiblePlayersMax),
        DetailedCharacters = Math.Clamp(o.DetailedCharacters, DetailedCharactersMin, DetailedCharactersMax),
        CharacterDistance = Math.Clamp(o.CharacterDistance, CharacterDistanceMin, CharacterDistanceMax),
        CharacterShadows = Enum.IsDefined(o.CharacterShadows) ? o.CharacterShadows : ShadowCasters.Self,
        SelfFx = Known(o.SelfFx),
        PartyFx = Known(o.PartyFx),
        AllyFx = Known(o.AllyFx),
        EnemyFx = Known(o.EnemyFx),
        ParticleDensity = Math.Clamp(o.ParticleDensity, ParticleDensityMin, ParticleDensityMax),
        NameplateDistance = Math.Clamp(o.NameplateDistance, NameplateDistanceMin, NameplateDistanceMax),
        SimulatedCapes = Math.Clamp(o.SimulatedCapes, 0, SimulatedCapesMax),
    };

    private static FxQuality Known(FxQuality quality) => Enum.IsDefined(quality) ? quality : FxQuality.Full;

    public static void Apply(CrowdOptions o)
    {
        var c = Clamp(o);
        if (c == Current) return;
        MaxVisiblePlayers = c.MaxVisiblePlayers;
        DetailedCharacters = c.DetailedCharacters;
        CharacterDistance = c.CharacterDistance;
        CharacterShadows = c.CharacterShadows;
        SelfFx = c.SelfFx;
        PartyFx = c.PartyFx;
        AllyFx = c.AllyFx;
        EnemyFx = c.EnemyFx;
        ParticleDensity = c.ParticleDensity;
        NameplateDistance = c.NameplateDistance;
        ShowOwnName = c.ShowOwnName;
        ShowPlayerNames = c.ShowPlayerNames;
        ShowNpcNames = c.ShowNpcNames;
        ShowMonsterNames = c.ShowMonsterNames;
        SimulatedCapes = c.SimulatedCapes;
        Changed?.Invoke();
    }

    public static CrowdOptions Current => new(
        MaxVisiblePlayers, DetailedCharacters, CharacterDistance, CharacterShadows,
        SelfFx, PartyFx, AllyFx, EnemyFx, ParticleDensity, NameplateDistance,
        ShowOwnName, ShowPlayerNames, ShowNpcNames, ShowMonsterNames, SimulatedCapes);
}

public readonly record struct CrowdOptions(
    int MaxVisiblePlayers,
    int DetailedCharacters,
    float CharacterDistance,
    ShadowCasters CharacterShadows,
    FxQuality SelfFx,
    FxQuality PartyFx,
    FxQuality AllyFx,
    FxQuality EnemyFx,
    float ParticleDensity,
    float NameplateDistance,
    bool ShowOwnName,
    bool ShowPlayerNames,
    bool ShowNpcNames,
    bool ShowMonsterNames,
    int SimulatedCapes);
