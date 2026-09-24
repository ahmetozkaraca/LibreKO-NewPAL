using System.Collections.Frozen;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

public static class FeatureGate
{
    private const int None = 0;
    private const byte NoSub = 0;

    private sealed record Rule(Func<byte, GameFeature> Feature, Func<Packet, UserSession, Packet?> Refusal);

    private static readonly FrozenDictionary<GameOpcodes, Rule> Rules = new Dictionary<GameOpcodes, Rule>
    {
        [GameOpcodes.GS_VIP_WAREHOUSE] = Whole(GameFeature.VipWarehouse, (p, _) => VipWarehouse(p)),
        [GameOpcodes.GS_RENTAL] = Whole(GameFeature.Rental, (p, _) => Rental(p)),
        [GameOpcodes.GS_LOTTERY] = Whole(GameFeature.Lottery, (p, _) => Lottery(p)),
        [GameOpcodes.GS_COLLECTION_RACE] = Whole(GameFeature.CollectionRace, (_, _) => CollectionRacePacketWriter.Close()),
        [GameOpcodes.GS_EVENT_BOARD] = new(EventBoardFeature, (p, _) => EventBoard(p)),
        [GameOpcodes.GS_FORTUNE] = Whole(GameFeature.RewardDraws, (p, _) => Fortune(p)),
        [GameOpcodes.GS_AUCTION] = Whole(GameFeature.Auction, (p, _) => Auction(p)),
        [GameOpcodes.GS_BOUNTY] = Whole(GameFeature.Bounty, (p, _) => Bounty(p)),
        [GameOpcodes.GS_TOURNAMENT] = Whole(GameFeature.Tournament, (p, _) => Tournament(p)),
        [GameOpcodes.GS_FORCES] = Whole(GameFeature.Forces, (p, _) => Forces(p)),
        [GameOpcodes.GS_GLOBAL_MAP] = Whole(GameFeature.GlobalMap, (p, _) => GlobalMap(p)),
        [GameOpcodes.GS_NATION_TAX] = Whole(GameFeature.NationTax, (p, _) => NationTax(p)),
        [GameOpcodes.GS_KING] = Whole(GameFeature.KingSystem, (p, _) => King(p)),
        [GameOpcodes.GS_SIEGE] = Whole(GameFeature.Siege, (p, _) => Siege(p)),
        [GameOpcodes.GS_REBIRTH] = Whole(GameFeature.Rebirth, (_, _) => RebirthPacketWriter.Result(RebirthSubOpcode.Result, None)),
        [GameOpcodes.GS_CLASS_CHANGE] = new(ClassChangeFeature, (p, _) => ClassChangeRebirth(p)),
        [GameOpcodes.GS_GENIE] = Whole(GameFeature.Genie, (p, _) => Genie(p)),
        [GameOpcodes.GS_GENIE_SYSTEM] = Whole(GameFeature.Genie, GenieSystem),
        [GameOpcodes.GS_PET] = Whole(GameFeature.Pets, (_, _) => null),
        [GameOpcodes.GS_GUARD_PET] = Whole(GameFeature.Pets, (p, _) => GuardPet(p)),
        [GameOpcodes.GS_DISGUISE] = Whole(GameFeature.Disguise, (p, _) => Disguise(p)),
        [GameOpcodes.GS_CHANGE_HAIR] = Whole(GameFeature.BeautyShop,
            (_, _) => PreGamePacketWriter.ChangeHairResult(PreGamePacketWriter.ChangeHairFailed)),
        [GameOpcodes.GS_CHATROOM] = Whole(GameFeature.ChatRooms, (p, _) => ChatRoom(p)),
        [GameOpcodes.GS_FISHING_HALL] = Whole(GameFeature.FishingHall, (p, _) => FishingHall(p)),
        [GameOpcodes.GS_ITEM_UPGRADE] = new(ItemUpgradeFeature,
            (_, _) => ItemUpgradePacketWriter.BifrostExchangeResult(ItemUpgradePacketWriter.BifrostResult.Rejected)),
        [GameOpcodes.GS_RING_UPGRADE] = Whole(GameFeature.RingUpgrade, (p, _) => RingUpgrade(p)),
        [GameOpcodes.GS_ITEM_COMBINE] = Whole(GameFeature.ItemCombine, (p, _) => ItemCombine(p)),
    }.ToFrozenDictionary();

    public static bool Covers(GameOpcodes opcode) => Rules.ContainsKey(opcode);

    public static string DisabledText(GameFeature feature) => $"{feature} is disabled on this server.";

    public static Packet DisabledNotice(UserSession session, GameFeature feature) =>
        ChatPacketWriter.SystemNotice((byte)session.Nation, DisabledText(feature));

    public static GameFeature CommandFeature(string command) => command switch
    {
        "cropen" or "crclose" or "crstatus" => GameFeature.CollectionRace,
        "lottery" => GameFeature.Lottery,
        _ => GameFeature.None,
    };

    public static GameFeature FeatureOf(GameOpcodes opcode, Packet packet)
    {
        if (!Rules.TryGetValue(opcode, out var rule))
            return GameFeature.None;

        var sub = ReadSub(packet);
        packet.ResetOffset();
        return rule.Feature(sub);
    }

    public static Packet? Refusal(GameOpcodes opcode, Packet packet, UserSession session) =>
        Rules.TryGetValue(opcode, out var rule) ? rule.Refusal(packet, session) : null;

    private static Rule Whole(GameFeature feature, Func<Packet, UserSession, Packet?> refusal) =>
        new(_ => feature, refusal);

    private static byte ReadSub(Packet packet) => packet.RemainingBytes >= 1 ? packet.ReadByte() : NoSub;

    private static int ReadId(Packet packet) => packet.RemainingBytes >= sizeof(int) ? packet.ReadInt() : None;

    private static GameFeature EventBoardFeature(byte sub) => (EventBoardSubOpcode)sub switch
    {
        EventBoardSubOpcode.AttendanceBoard or EventBoardSubOpcode.AttendanceClaim => GameFeature.Attendance,
        EventBoardSubOpcode.RouletteOpen or EventBoardSubOpcode.RouletteAck
            or EventBoardSubOpcode.RouletteSpin or EventBoardSubOpcode.RoulettePrizeList => GameFeature.RewardDraws,
        _ => GameFeature.None,
    };

    private static GameFeature ClassChangeFeature(byte sub) => (ClassChangeSubOpcode)sub
        is ClassChangeSubOpcode.RebirthStatChange or ClassChangeSubOpcode.RebirthStatReset
        ? GameFeature.Rebirth
        : GameFeature.None;

    private static GameFeature ItemUpgradeFeature(byte sub) => (ItemUpgradeSubOpcode)sub == ItemUpgradeSubOpcode.BifrostExchange
        ? GameFeature.ChaoticGenerator
        : GameFeature.None;

    private static Packet VipWarehouse(Packet packet)
    {
        var sub = (VipWarehouseSubOpcode)ReadSub(packet);
        return sub == VipWarehouseSubOpcode.EnterPassword
            ? WarehousePacketWriter.VipResult(VipWarehouseSubOpcode.Open, VipWarehouseResult.Expired)
            : WarehousePacketWriter.VipResult(sub, VipWarehouseResult.Failed);
    }

    private static Packet? Rental(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            MiscPacketCoordinator.RentalList => RentalPacketWriter.Catalog(sub, []),
            MiscPacketCoordinator.RentalRent => RentalPacketWriter.RentResult(sub, RentalPacketWriter.Failed, ReadId(packet)),
            _ => null,
        };
    }

    private static Packet? Lottery(Packet packet) => ReadSub(packet) switch
    {
        LotteryPacketCoordinator.SubReqState => LotteryPacketWriter.InactiveState(),
        LotteryPacketCoordinator.SubReqJoin => LotteryPacketWriter.JoinAck(false, DisabledText(GameFeature.Lottery), None, None),
        _ => null,
    };

    private static Packet? EventBoard(Packet packet)
    {
        var sub = (EventBoardSubOpcode)ReadSub(packet);
        return sub switch
        {
            EventBoardSubOpcode.AttendanceBoard or EventBoardSubOpcode.AttendanceClaim =>
                AttendancePacketWriter.Result(sub, AttendancePacketCoordinator.BoardChannel, AttendancePacketCoordinator.ResultFailed),
            EventBoardSubOpcode.RouletteOpen => RoulettePacketWriter.Open(None),
            EventBoardSubOpcode.RouletteSpin => RoulettePacketWriter.Spin(RoulettePacketWriter.ResultFail, None, None),
            _ => null,
        };
    }

    private static Packet? Fortune(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            FortunePacketCoordinator.FortuneSubStatus => FortunePacketWriter.Status(sub, false),
            FortunePacketCoordinator.FortuneSubDraw => FortunePacketWriter.DrawResult(
                sub, FortunePacketWriter.Failed, FortunePacketWriter.NoReward, FortunePacketWriter.NoReward),
            _ => null,
        };
    }

    private static Packet? Auction(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            AuctionPacketCoordinator.AuctionSubList => AuctionPacketWriter.Listing(sub, []),
            AuctionPacketCoordinator.AuctionSubRegister => AuctionPacketWriter.Registered(sub, AuctionPacketWriter.Failed, None),
            AuctionPacketCoordinator.AuctionSubBid or AuctionPacketCoordinator.AuctionSubBuyout =>
                AuctionPacketWriter.BidResult(sub, AuctionPacketWriter.Failed, ReadId(packet), None),
            AuctionPacketCoordinator.AuctionSubCancel => AuctionPacketWriter.Cancelled(sub, AuctionPacketWriter.Failed, ReadId(packet)),
            _ => null,
        };
    }

    private static Packet? Bounty(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            BountyPacketCoordinator.BountySubList => BountyPacketWriter.BountyList(sub, []),
            BountyPacketCoordinator.BountySubPost => BountyPacketWriter.Result(sub, BountyPacketWriter.Failed),
            BountyPacketCoordinator.BountySubClaim => BountyPacketWriter.BountyResult(sub, BountyPacketWriter.Failed, ReadId(packet)),
            _ => null,
        };
    }

    private static Packet? Tournament(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            TournamentPacketCoordinator.TournamentSubStatus => TournamentPacketWriter.Status(sub, false, None, None),
            TournamentPacketCoordinator.TournamentSubRegister or TournamentPacketCoordinator.TournamentSubUnregister =>
                TournamentPacketWriter.Result(sub, TournamentPacketWriter.NotRegistered),
            _ => null,
        };
    }

    private static Packet? Forces(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            ForcesPacketCoordinator.ForcesSubStatus => ForcesPacketWriter.Status(sub, false, None, None, None),
            ForcesPacketCoordinator.ForcesSubJoin or ForcesPacketCoordinator.ForcesSubLeave =>
                ForcesPacketWriter.Result(sub, ForcesPacketWriter.NotJoined),
            _ => null,
        };
    }

    private static Packet? GlobalMap(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub == GlobalMapPacketCoordinator.GlobalMapSubList ? GlobalMapPacketWriter.ZoneList(sub, []) : null;
    }

    private static Packet? NationTax(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub == NationTaxPacketCoordinator.NationTaxSubStatus ? NationTaxPacketWriter.Status(sub, None, None, None) : null;
    }

    private static Packet? King(Packet packet)
    {
        var sub = ReadSub(packet);
        var op = ReadSub(packet);
        return sub switch
        {
            KingPacketConstants.Election => KingElection(packet, op),
            KingPacketConstants.Tax or KingPacketConstants.Event => KingPacketWriter.Flag(sub, op, KingPacketWriter.FlagRefused),
            KingPacketConstants.Npc => KingPacketWriter.KingNpc(sub, string.Empty),
            KingPacketConstants.NationIntro => KingPacketWriter.NationIntro(sub, KingPacketWriter.FlagRefused, string.Empty, None, None),
            _ => null,
        };
    }

    private static Packet? KingElection(Packet packet, byte op) => op switch
    {
        KingPacketConstants.ElectionSchedule =>
            KingPacketWriter.Flag(KingPacketConstants.Election, op, KingPacketWriter.FlagRefused),
        KingPacketConstants.ElectionNominate =>
            KingPacketWriter.Result(KingPacketConstants.Election, op, KingElectionPacketService.NominateWrongStage),
        KingPacketConstants.ElectionResign =>
            KingPacketWriter.Result(KingPacketConstants.Election, op, KingElectionPacketService.ResignWrongStage),
        KingPacketConstants.ElectionPoll => KingPacketWriter.PollResult(
            KingPacketConstants.Election, op, ReadSub(packet), KingElectionPacketService.PollWrongStage),
        KingPacketConstants.ElectionNoticeBoard when ReadSub(packet) == KingPacketConstants.CandidacyBoardWrite =>
            KingPacketWriter.NoticeBoardResult(KingPacketConstants.CandidacyBoardWrite, KingPacketConstants.Election,
                op, KingElectionPacketService.BoardWriteWrongStage),
        _ => null,
    };

    private static Packet? Siege(Packet packet) =>
        ReadSub(packet) == NationSystemsPacketCoordinator.SiegeCastleFlag
            ? SiegePacketWriter.CastleFlag(NationSystemsPacketCoordinator.SiegeCastleFlag, null)
            : null;

    private static Packet ClassChangeRebirth(Packet packet) =>
        ClassChangePacketWriter.Failure((ClassChangeSubOpcode)ReadSub(packet), ResetResult.Refused, None);

    private static Packet? Genie(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            GeniePacketCoordinator.GenieSubStatus => GeniePacketWriter.Status(sub, string.Empty, false),
            GeniePacketCoordinator.GenieSubClaim => GeniePacketWriter.ClaimResult(sub, GeniePacketWriter.Failed, GeniePacketWriter.NoReward),
            _ => null,
        };
    }

    private static Packet? GenieSystem(Packet packet, UserSession session) =>
        ReadSub(packet) == GenieSystemPacketWriter.InfoRequest ? GenieSystemPacketWriter.Stopped(session.GenieMinutes) : null;

    private static Packet? GuardPet(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub == GuardPetPacketCoordinator.GuardPetSubStatus ? GuardPetPacketWriter.Status(sub, false, None, None) : null;
    }

    private static Packet? Disguise(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            DisguisePacketCoordinator.DisguiseSubList => DisguisePacketWriter.DisguiseList(sub, []),
            DisguisePacketCoordinator.DisguiseSubApply or DisguisePacketCoordinator.DisguiseSubRemove =>
                DisguisePacketWriter.Result(sub, DisguisePacketWriter.Failed, ReadId(packet)),
            _ => null,
        };
    }

    private static Packet? ChatRoom(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            ChatRoomPacketCoordinator.ChatRoomSubList => ChatRoomPacketWriter.RoomList(sub, []),
            ChatRoomPacketCoordinator.ChatRoomSubCreate or ChatRoomPacketCoordinator.ChatRoomSubJoin =>
                ChatRoomPacketWriter.RoomResult(sub, ChatRoomPacketWriter.Failed, ChatRoomPacketWriter.NoRoomId),
            ChatRoomPacketCoordinator.ChatRoomSubLeave => ChatRoomPacketWriter.Result(sub, ChatRoomPacketWriter.Failed),
            _ => null,
        };
    }

    private static Packet? FishingHall(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub == FishingHallPacketCoordinator.FishingHallSubList ? FishingHallPacketWriter.Rankings(sub, []) : null;
    }

    private static Packet? RingUpgrade(Packet packet) => (RingUpgradeSubOpcode)ReadSub(packet) switch
    {
        RingUpgradeSubOpcode.Status => RingUpgradePacketWriter.Status(RingUpgradeSubOpcode.Status, None),
        RingUpgradeSubOpcode.Upgrade => RingUpgradePacketWriter.UpgradeResult(
            RingUpgradeSubOpcode.Upgrade, RingUpgradeResult.NotUpgradeable, None),
        _ => null,
    };

    private static Packet? ItemCombine(Packet packet)
    {
        var sub = ReadSub(packet);
        return sub switch
        {
            ItemCombinePacketCoordinator.ItemCombineSubList => ItemCombinePacketWriter.RecipeList(sub, []),
            ItemCombinePacketCoordinator.ItemCombineSubCombine =>
                ItemCombinePacketWriter.Result(sub, ItemCombinePacketWriter.Failed, ItemCombinePacketWriter.NoItemId),
            _ => null,
        };
    }
}
