using System;

namespace LibreKO.Domain;

[Flags]
public enum GameFeature : uint
{
    None = 0,
    VipWarehouse = 1u << 0,
    Rental = 1u << 1,
    Lottery = 1u << 2,
    CollectionRace = 1u << 3,
    Attendance = 1u << 4,
    RewardDraws = 1u << 5,
    Auction = 1u << 6,
    Bounty = 1u << 7,
    Tournament = 1u << 8,
    Forces = 1u << 9,
    GlobalMap = 1u << 10,
    NationTax = 1u << 11,
    KingSystem = 1u << 12,
    Siege = 1u << 13,
    Rebirth = 1u << 14,
    Genie = 1u << 15,
    Pets = 1u << 16,
    Disguise = 1u << 17,
    BeautyShop = 1u << 18,
    ChatRooms = 1u << 19,
    FishingHall = 1u << 20,
    ChaoticGenerator = 1u << 21,
    RingUpgrade = 1u << 22,
    ItemCombine = 1u << 23,
}

public readonly record struct FeatureSet(GameFeature Disabled)
{
    public static readonly FeatureSet AllEnabled = new(GameFeature.None);

    public bool IsEnabled(GameFeature feature) => (Disabled & feature) == GameFeature.None;
}
