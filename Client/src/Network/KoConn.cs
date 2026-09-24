
namespace LibreKO.Network;

public sealed class KoConn : FramedConn
{
    protected override Packet? BuildIncoming(Packet raw)
    {
        if (raw.GetOpcode() == (byte)GameOpcodes.GS_COMPRESS_PACKET)
            return Packet.Decompress(raw);
        return raw;
    }
}
