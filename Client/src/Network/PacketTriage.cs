using System.Collections.Generic;
using LibreKO.Domain;

namespace LibreKO.Network;

public static class PacketTriage
{
    private const int AttackerOffset = 2;
    private const int AttackTargetOffset = 6;
    private const int MagicSubOffset = 0;
    private const int MagicCasterOffset = 5;
    private const int MagicTargetOffset = 9;
    private const int SubjectOffset = 0;

    private static readonly HashSet<GameOpcodes> Barriers = new()
    {
        GameOpcodes.GS_VERSION_CHECK,
        GameOpcodes.GS_LOGIN,
        GameOpcodes.GS_KICKOUT,
        GameOpcodes.GS_NATION_SELECT,
        GameOpcodes.GS_CREATE_CHARACTER,
        GameOpcodes.GS_ALLCHAR_INFO_REQ,
        GameOpcodes.GS_SELECT_CHARACTER,
        GameOpcodes.GS_MYINFO,
        GameOpcodes.GS_ZONE_CHANGE,
        GameOpcodes.GS_WARP,
        GameOpcodes.GS_REGENE,
    };

    private static readonly HashSet<GameOpcodes> SelfOnly = new()
    {
        GameOpcodes.GS_PING,
        GameOpcodes.GS_HP_CHANGE,
        GameOpcodes.GS_MSP_CHANGE,
        GameOpcodes.GS_EXP_CHANGE,
        GameOpcodes.GS_GOLD_CHANGE,
        GameOpcodes.GS_POINT_CHANGE,
        GameOpcodes.GS_WEIGHT_CHANGE,
        GameOpcodes.GS_LOYALTY_CHANGE,
        GameOpcodes.GS_SKILLDATA,
        GameOpcodes.GS_SKILLPT_CHANGE,
        GameOpcodes.GS_ITEM_MOVE,
        GameOpcodes.GS_ITEM_COUNT_CHANGE,
        GameOpcodes.GS_ITEM_GET,
        GameOpcodes.GS_ITEM_REMOVE,
        GameOpcodes.GS_ITEM_TRADE,
        GameOpcodes.GS_TRADE_NPC,
        GameOpcodes.GS_ITEM_UPGRADE,
        GameOpcodes.GS_REPAIR_NPC,
        GameOpcodes.GS_ITEM_REPAIR,
        GameOpcodes.GS_WAREHOUSE,
        GameOpcodes.GS_DURATION,
        GameOpcodes.GS_QUEST,
        GameOpcodes.GS_SELECT_MSG,
        GameOpcodes.GS_NPC_SAY,
        GameOpcodes.GS_CHAT_TARGET,
        GameOpcodes.GS_EXCHANGE,
        GameOpcodes.GS_FRIEND_PROCESS,
    };

    private static readonly HashSet<GameOpcodes> MoveOrdered = new()
    {
        GameOpcodes.GS_MOVE,
        GameOpcodes.GS_NPC_MOVE,
        GameOpcodes.GS_MOVE_BATCH,
        GameOpcodes.GS_EFFECT_BATCH,
        GameOpcodes.GS_ROTATE,
        GameOpcodes.GS_USER_INOUT,
        GameOpcodes.GS_NPC_INOUT,
        GameOpcodes.GS_REQ_USERIN,
        GameOpcodes.GS_REQ_NPCIN,
        GameOpcodes.GS_REGIONCHANGE,
        GameOpcodes.GS_NPC_REGION,
        GameOpcodes.GS_ATTACK,
        GameOpcodes.GS_MAGIC_PROCESS,
        GameOpcodes.GS_DEAD,
        GameOpcodes.GS_TARGET_HP,
        GameOpcodes.GS_STATE_CHANGE,
        GameOpcodes.GS_USERLOOK_CHANGE,
        GameOpcodes.GS_TIME,
        GameOpcodes.GS_WEATHER,
        GameOpcodes.GS_CHAT,
    };

    public static PacketLane Lane(Packet packet, int selfId)
    {
        var op = (GameOpcodes)packet.GetOpcode();
        if (Barriers.Contains(op)) return PacketLane.Barrier;
        if (SelfOnly.Contains(op) || InvolvesSelf(packet, op, selfId)) return PacketLane.Priority;
        return PacketLane.World;
    }

    public static bool KeepsMoveOrder(GameOpcodes op) => MoveOrdered.Contains(op) || SelfOnly.Contains(op);

    private static bool InvolvesSelf(Packet packet, GameOpcodes op, int selfId) => selfId != 0 && op switch
    {
        GameOpcodes.GS_ATTACK => Names(packet, AttackerOffset, selfId) || Names(packet, AttackTargetOffset, selfId),
        GameOpcodes.GS_MAGIC_PROCESS => SelfMagic(packet, selfId),
        GameOpcodes.GS_DEAD or GameOpcodes.GS_STATE_CHANGE => Names(packet, SubjectOffset, selfId),
        _ => false,
    };

    private static bool SelfMagic(Packet packet, int selfId)
    {
        if (!packet.TryPeekByte(MagicSubOffset, out byte sub)) return false;
        return sub == MagicSub.DurationExpired
            || Names(packet, MagicCasterOffset, selfId)
            || Names(packet, MagicTargetOffset, selfId);
    }

    private static bool Names(Packet packet, int offset, int selfId) =>
        packet.TryPeekInt(offset, out int id) && id == selfId;
}
