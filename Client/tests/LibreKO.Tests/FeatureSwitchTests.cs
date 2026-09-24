using System;
using LibreKO.Domain;
using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class FeatureSwitchTests
{
    private static readonly string[] WireOrder =
    [
        "VipWarehouse", "Rental", "Lottery", "CollectionRace", "Attendance", "RewardDraws", "Auction", "Bounty",
        "Tournament", "Forces", "GlobalMap", "NationTax", "KingSystem", "Siege", "Rebirth", "Genie", "Pets",
        "Disguise", "BeautyShop", "ChatRooms", "FishingHall", "ChaoticGenerator", "RingUpgrade", "ItemCombine",
    ];

    [Fact]
    public void EachFeatureOwnsTheBitTheServerSends()
    {
        for (int bit = 0; bit < WireOrder.Length; bit++)
            Assert.Equal(1u << bit, (uint)Enum.Parse<GameFeature>(WireOrder[bit]));
    }

    [Fact]
    public void TheDisabledMaskIsReadFromTheServerPacket()
    {
        var mask = GameFeature.Lottery | GameFeature.Pets;
        var packet = new Packet(GameOpcodes.GS_CLIENT_SETTINGS);
        packet.WriteUInt((uint)mask);

        var features = FeatureSwitches.Read(packet);

        Assert.False(features.IsEnabled(GameFeature.Lottery));
        Assert.False(features.IsEnabled(GameFeature.Pets));
        Assert.True(features.IsEnabled(GameFeature.Auction));
    }

    [Fact]
    public void AServerThatSendsNoMaskLeavesEverythingOn()
    {
        var features = FeatureSwitches.Read(new Packet(GameOpcodes.GS_CLIENT_SETTINGS));

        Assert.Equal(FeatureSet.AllEnabled, features);
        foreach (var feature in Enum.GetValues<GameFeature>())
            Assert.True(features.IsEnabled(feature));
    }

    [Fact]
    public void AHotkeyOfADisabledSystemIsNotBound()
    {
        var features = new FeatureSet(GameFeature.Lottery | GameFeature.RewardDraws);

        Assert.False(KeyBinds.Allows(KeyAction.Lottery, features));
        Assert.False(KeyBinds.Allows(KeyAction.Fortune, features));
        Assert.False(KeyBinds.Allows(KeyAction.Roulette, features));
        Assert.True(KeyBinds.Allows(KeyAction.Auction, features));
        Assert.True(KeyBinds.Allows(KeyAction.Inventory, features));
        Assert.True(KeyBinds.Allows(KeyAction.PowerUpStore, features));
    }

    [Fact]
    public void EveryHotkeyIsBoundWhenNothingIsDisabled()
    {
        foreach (var action in Enum.GetValues<KeyAction>())
            Assert.True(KeyBinds.Allows(action, FeatureSet.AllEnabled));
    }
}
