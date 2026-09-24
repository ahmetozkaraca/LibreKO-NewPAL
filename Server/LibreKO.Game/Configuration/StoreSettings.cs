using System.ComponentModel.DataAnnotations;

namespace LibreKO.Game.Configuration;

public class StoreSettings
{
    public const byte PremiumType = 14;
    public const int PremiumEntryId = 1;
    public const byte PremiumCategoryId = 1;
    public const int GoldPremiumVoucherItemId = 300080930;
    public const int DefaultPremiumPrice = 100;
    public const int DefaultPremiumDays = 30;
    public const int DefaultPremiumBonusPercent = 5;
    public const int MaxPremiumDays = 365;
    public const int MaxBonusPercent = 1000;

    public bool SinglePremium { get; set; }

    [Range(1, int.MaxValue)]
    public int PremiumPrice { get; set; } = DefaultPremiumPrice;

    [Range(1, MaxPremiumDays)]
    public int PremiumDays { get; set; } = DefaultPremiumDays;

    [Range(0, MaxBonusPercent)]
    public int PremiumExpPercent { get; set; } = DefaultPremiumBonusPercent;

    [Range(0, MaxBonusPercent)]
    public int PremiumDropPercent { get; set; } = DefaultPremiumBonusPercent;

    public int PremiumIconItemId { get; set; } = GoldPremiumVoucherItemId;

    public string PremiumName { get; set; } = "Premium";

    public string PremiumDescription { get; set; } = "Premium account: bonus experience and drop rate.";

    public bool IsStorePremium(byte premiumType) => SinglePremium && premiumType == PremiumType;
}
