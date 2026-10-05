namespace LibreKO.Network;

public static class MoveWire
{
    public const byte EchoFinish = 0;
    public const byte EchoStart = 1;
    public const byte EchoMove = 3;
    public const int PlayerEntryBytes =
        sizeof(int) + sizeof(ushort) + sizeof(ushort) + sizeof(ushort) + sizeof(short) + sizeof(byte);
    public const int NpcEntryBytes =
        sizeof(byte) + sizeof(int) + sizeof(short) + sizeof(short) + sizeof(short) + sizeof(ushort);

    private const float PositionScale = 10f;

    public static EntityMove ReadPlayer(Packet p, out int id)
    {
        id = p.ReadInt();
        float x = p.ReadUShort() / PositionScale;
        float z = p.ReadUShort() / PositionScale;
        float y = p.ReadUShort() / PositionScale;
        short speed = p.ReadShort();
        byte echo = p.RemainingBytes >= sizeof(byte) ? p.ReadByte() : EchoFinish;
        return new EntityMove(x, z, y, speed / PositionScale, echo != EchoFinish);
    }

    public static EntityMove ReadNpc(Packet p, out int id)
    {
        p.ReadByte();
        id = p.ReadInt();
        float x = p.ReadShort() / PositionScale;
        float z = p.ReadShort() / PositionScale;
        float y = p.ReadShort() / PositionScale;
        ushort rate = p.ReadUShort();
        return new EntityMove(x, z, y, rate / PositionScale, true);
    }
}
