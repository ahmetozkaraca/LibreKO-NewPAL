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

    public static int MaxVisiblePlayers { get; private set; } = 500;
    public static int DetailedCharacters { get; private set; } = 40;
    public static float CharacterDistance { get; private set; } = 160f;
    public static ShadowCasters CharacterShadows { get; private set; } = ShadowCasters.Self;
    public static FxQuality SelfFx { get; private set; } = FxQuality.Full;
    public static FxQuality PartyFx { get; private set; } = FxQuality.Full;
    public static FxQuality AllyFx { get; private set; } = FxQuality.Full;
    public static FxQuality EnemyFx { get; private set; } = FxQuality.Full;
    public static float ParticleDensity { get; private set; } = 1f;
    public static float NameplateDistance { get; private set; } = 40f;
    public static bool ShowOwnName { get; private set; } = true;
    public static bool ShowPlayerNames { get; private set; } = true;
    public static bool ShowNpcNames { get; private set; } = true;
    public static bool ShowMonsterNames { get; private set; } = true;
    public static int SimulatedCapes { get; private set; } = 10;

    public static event Action? Changed;

    public static void Apply(CrowdOptions o)
    {
        MaxVisiblePlayers = Math.Clamp(o.MaxVisiblePlayers, MaxVisiblePlayersMin, MaxVisiblePlayersMax);
        DetailedCharacters = Math.Clamp(o.DetailedCharacters, DetailedCharactersMin, DetailedCharactersMax);
        CharacterDistance = Math.Clamp(o.CharacterDistance, CharacterDistanceMin, CharacterDistanceMax);
        CharacterShadows = o.CharacterShadows;
        SelfFx = o.SelfFx;
        PartyFx = o.PartyFx;
        AllyFx = o.AllyFx;
        EnemyFx = o.EnemyFx;
        ParticleDensity = Math.Clamp(o.ParticleDensity, ParticleDensityMin, ParticleDensityMax);
        NameplateDistance = Math.Clamp(o.NameplateDistance, NameplateDistanceMin, NameplateDistanceMax);
        ShowOwnName = o.ShowOwnName;
        ShowPlayerNames = o.ShowPlayerNames;
        ShowNpcNames = o.ShowNpcNames;
        ShowMonsterNames = o.ShowMonsterNames;
        SimulatedCapes = Math.Clamp(o.SimulatedCapes, 0, SimulatedCapesMax);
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
