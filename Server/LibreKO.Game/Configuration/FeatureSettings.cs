namespace LibreKO.Game.Configuration;

public class FeatureSettings
{
    public bool VipWarehouse { get; set; } = true;
    public bool Rental { get; set; } = true;
    public bool Lottery { get; set; } = true;
    public bool CollectionRace { get; set; } = true;
    public bool Attendance { get; set; } = true;
    public bool RewardDraws { get; set; } = true;
    public bool Auction { get; set; } = true;
    public bool Bounty { get; set; } = true;
    public bool Tournament { get; set; } = true;
    public bool Forces { get; set; } = true;
    public bool GlobalMap { get; set; } = true;
    public bool NationTax { get; set; } = true;
    public bool KingSystem { get; set; } = true;
    public bool Siege { get; set; } = true;
    public bool Rebirth { get; set; } = true;
    public bool Genie { get; set; } = true;
    public bool Pets { get; set; } = true;
    public bool Disguise { get; set; } = true;
    public bool BeautyShop { get; set; } = true;
    public bool ChatRooms { get; set; } = true;
    public bool FishingHall { get; set; } = true;
    public bool ChaoticGenerator { get; set; } = true;
    public bool RingUpgrade { get; set; } = true;
    public bool ItemCombine { get; set; } = true;

    public GameFeature Disabled =>
        Off(VipWarehouse, GameFeature.VipWarehouse)
        | Off(Rental, GameFeature.Rental)
        | Off(Lottery, GameFeature.Lottery)
        | Off(CollectionRace, GameFeature.CollectionRace)
        | Off(Attendance, GameFeature.Attendance)
        | Off(RewardDraws, GameFeature.RewardDraws)
        | Off(Auction, GameFeature.Auction)
        | Off(Bounty, GameFeature.Bounty)
        | Off(Tournament, GameFeature.Tournament)
        | Off(Forces, GameFeature.Forces)
        | Off(GlobalMap, GameFeature.GlobalMap)
        | Off(NationTax, GameFeature.NationTax)
        | Off(KingSystem, GameFeature.KingSystem)
        | Off(Siege, GameFeature.Siege)
        | Off(Rebirth, GameFeature.Rebirth)
        | Off(Genie, GameFeature.Genie)
        | Off(Pets, GameFeature.Pets)
        | Off(Disguise, GameFeature.Disguise)
        | Off(BeautyShop, GameFeature.BeautyShop)
        | Off(ChatRooms, GameFeature.ChatRooms)
        | Off(FishingHall, GameFeature.FishingHall)
        | Off(ChaoticGenerator, GameFeature.ChaoticGenerator)
        | Off(RingUpgrade, GameFeature.RingUpgrade)
        | Off(ItemCombine, GameFeature.ItemCombine);

    public bool IsEnabled(GameFeature feature) => (Disabled & feature) == GameFeature.None;

    private static GameFeature Off(bool enabled, GameFeature feature) => enabled ? GameFeature.None : feature;
}
