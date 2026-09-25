namespace LibreKO.Network;

public sealed class KoConn : FramedConn
{
    private static readonly WireProtocol Game = new GameProtocol();

    protected override WireProtocol NewProtocol() => Game;

    private sealed class GameProtocol : WireProtocol
    {
        public override Packet? BuildIncoming(Packet raw)
        {
            var packet = raw.GetOpcode() == (byte)GameOpcodes.GS_COMPRESS_PACKET ? Packet.Decompress(raw) : raw;
            if (packet?.GetOpcode() == (byte)GameOpcodes.GS_MOVE_BATCH)
                packet.Decoded = MoveBatchFrame.Decode(packet);
            return packet;
        }
    }
}
