using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;

namespace LibreKO.Game.World;

[Flags]
public enum CombatStance : byte
{
    None = 0,
    Dagger = 1,
    Bow = 2,
    Shield = 4,
}

public static class CombatStances
{
    public static CombatStance Of(UserSession session, IGameDataService gameData) =>
        InHand(session, session.Hands.Right, gameData) | InHand(session, session.Hands.Left, gameData);

    public static bool Allows(this CombatStance stance, CatalogStance required) => required switch
    {
        CatalogStance.Dagger => stance.HasFlag(CombatStance.Dagger),
        CatalogStance.Bow => stance.HasFlag(CombatStance.Bow),
        CatalogStance.Shield => stance.HasFlag(CombatStance.Shield),
        _ => true,
    };

    private static CombatStance InHand(UserSession session, int slot, IGameDataService gameData)
    {
        var item = HandLayout.ItemAt(session.Inventory, slot);
        if (item.IsEmpty || gameData.GetItem(item.ItemId) is not { } data)
            return CombatStance.None;

        return data.IsShield() ? CombatStance.Shield
            : data.IsBow() ? CombatStance.Bow
            : data.Category == ItemKind.Dagger ? CombatStance.Dagger
            : CombatStance.None;
    }
}
