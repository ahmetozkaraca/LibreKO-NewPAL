using LibreKO.Common.Domain.Services;
using LibreKO.Game.Configuration;

namespace LibreKO.Game.World;

public static class PremiumBonus
{
    public static int DropPercent(StoreSettings store, IGameDataService gameData, byte premiumType) =>
        store.IsStorePremium(premiumType)
            ? store.PremiumDropPercent
            : gameData.GetPremiumProperty(premiumType, PremiumPropertyType.Drop);
}
