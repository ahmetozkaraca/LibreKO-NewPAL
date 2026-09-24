namespace LibreKO;

public static partial class KeyBinds
{
    public static GameFeature FeatureOf(KeyAction action) => action switch
    {
        KeyAction.WorldMap => GameFeature.GlobalMap,
        KeyAction.Pet => GameFeature.Pets,
        KeyAction.Rebirth => GameFeature.Rebirth,
        KeyAction.King => GameFeature.KingSystem,
        KeyAction.Siege => GameFeature.Siege,
        KeyAction.VipWarehouse => GameFeature.VipWarehouse,
        KeyAction.Lottery => GameFeature.Lottery,
        KeyAction.Auction => GameFeature.Auction,
        KeyAction.Attendance => GameFeature.Attendance,
        KeyAction.Bounty => GameFeature.Bounty,
        KeyAction.Tournament => GameFeature.Tournament,
        KeyAction.Disguise => GameFeature.Disguise,
        KeyAction.NationForce => GameFeature.Forces,
        KeyAction.ChatRooms => GameFeature.ChatRooms,
        KeyAction.Fortune or KeyAction.Roulette => GameFeature.RewardDraws,
        KeyAction.ItemCombine => GameFeature.ItemCombine,
        KeyAction.FishingHall => GameFeature.FishingHall,
        KeyAction.RingUpgrade => GameFeature.RingUpgrade,
        KeyAction.Genie => GameFeature.Genie,
        KeyAction.Rentals => GameFeature.Rental,
        _ => GameFeature.None,
    };

    public static bool Allows(KeyAction action, FeatureSet features) => features.IsEnabled(FeatureOf(action));
}
