namespace LibreKO.Game.Protocol;

public enum PlayStyleSubOpcode : byte
{
    Layout = 1,
    State = 2,
    Opening = 3,
    Riposte = 4,
    CooldownReset = 5,
    Sanctuary = 6,
    Field = 7,
}
