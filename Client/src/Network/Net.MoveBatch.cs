namespace LibreKO.Network;

public partial class Net
{
    private const byte ClientSettingsSubCapabilities = 4;
    private const int PlayerMoveEntryBytes =
        sizeof(int) + sizeof(ushort) + sizeof(ushort) + sizeof(ushort) + sizeof(short) + sizeof(byte);
    private const int NpcMoveEntryBytes =
        sizeof(byte) + sizeof(int) + sizeof(short) + sizeof(short) + sizeof(short) + sizeof(ushort);

    private void HandleMoveBatch(Packet p)
    {
        MoveBatchReader.ForEachEntry(p, PlayerMoveEntryBytes, HandleMove);
        MoveBatchReader.ForEachEntry(p, NpcMoveEntryBytes, HandleNpcMove);
    }

    public void SendMoveBatchSupport()
    {
        var p = new Packet(GameOpcodes.GS_CLIENT_SETTINGS);
        p.WriteByte(ClientSettingsSubCapabilities);
        p.WriteUInt((uint)ClientCapabilities.MoveBatch);
        _conn.Send(p);
    }
}
