using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Enums;

namespace LibreKO.Game.World;

public static class GameMasterAuthority
{
    public static bool Holds(Account account, Character character) =>
        character.IsGameMaster || account.Authority == AccountAuthority.GameMaster;
}
