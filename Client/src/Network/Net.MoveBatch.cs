using System;

namespace LibreKO.Network;

public partial class Net
{
    private const byte ClientSettingsSubCapabilities = 4;
    private const int MoveBatchCountBytes = sizeof(short);
    private const int PlayerMoveEntryBytes =
        sizeof(int) + sizeof(ushort) + sizeof(ushort) + sizeof(ushort) + sizeof(short) + sizeof(byte);
    private const int NpcMoveEntryBytes =
        sizeof(byte) + sizeof(int) + sizeof(short) + sizeof(short) + sizeof(short) + sizeof(ushort);

    private void HandleMoveBatch(Packet p)
    {
        HandleMoveBatchEntries(p, GameOpcodes.GS_MOVE, PlayerMoveEntryBytes, HandleMove);
        HandleMoveBatchEntries(p, GameOpcodes.GS_NPC_MOVE, NpcMoveEntryBytes, HandleNpcMove);
    }

    private static void HandleMoveBatchEntries(Packet p, GameOpcodes opcode, int entryBytes, Action<Packet> handle)
    {
        if (p.RemainingBytes < MoveBatchCountBytes) return;
        int count = p.ReadShort();
        for (int i = 0; i < count && p.RemainingBytes >= entryBytes; i++)
        {
            var entry = new Packet(opcode);
            entry.WriteBytes(p.ReadBytes(entryBytes));
            handle(entry);
        }
    }

    public void SendMoveBatchSupport()
    {
        var p = new Packet(GameOpcodes.GS_CLIENT_SETTINGS);
        p.WriteByte(ClientSettingsSubCapabilities);
        p.WriteUInt((uint)ClientCapabilities.MoveBatch);
        _conn.Send(p);
    }
}
