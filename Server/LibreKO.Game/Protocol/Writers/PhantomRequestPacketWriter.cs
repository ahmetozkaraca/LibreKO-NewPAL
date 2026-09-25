using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.Protocol.Writers;

public static class PhantomRequestPacketWriter
{
    public static Packet Move(ushort x, ushort z, ushort y, short speed, byte echo)
    {
        var packet = new Packet(GameOpcodes.GS_MOVE);
        packet.WriteUShort(x);
        packet.WriteUShort(z);
        packet.WriteUShort(y);
        packet.WriteShort(speed);
        packet.WriteByte(echo);
        packet.WriteUShort(x);
        packet.WriteUShort(z);
        packet.WriteUShort(y);
        return packet;
    }

    public static Packet Magic(MagicProcessOpcode opcode, int skillId, int casterId, int targetId, int centreX = 0, int centreZ = 0)
    {
        var packet = new Packet(GameOpcodes.GS_MAGIC_PROCESS);
        packet.WriteByte((byte)opcode);
        packet.WriteInt(skillId);
        packet.WriteInt(casterId);
        packet.WriteInt(targetId);
        packet.WriteInt(centreX);
        packet.WriteInt(0);
        packet.WriteInt(centreZ);
        for (var slot = CentreSlots; slot < MagicProcessPacketWriter.PayloadSlotCount; slot++)
            packet.WriteInt(0);
        return packet;
    }

    private const int CentreSlots = 3;
}
