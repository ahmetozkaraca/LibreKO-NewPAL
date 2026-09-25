using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.Protocol.Writers;

public static class MoveBatchPacketWriter
{
    public const int MaxMovesPerKind = 500;

    private const int CountSize = sizeof(short);

    public readonly record struct PlayerMove(int CharacterId, ushort X, ushort Z, ushort Y, short Speed, byte Echo);

    public readonly record struct NpcMove(int UniqueId, short X, short Z, short Y, ushort Rate);

    public static byte[] Record(PlayerMove move) =>
        Single(move).Payload.ToArray();

    public static Packet Batch(ReadOnlySpan<byte[]> playerRecords, ReadOnlySpan<NpcMove> npcs)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(playerRecords.Length, MaxMovesPerKind);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(npcs.Length, MaxMovesPerKind);

        var packet = Packet.Rented(
            GameOpcodes.GS_MOVE_BATCH,
            2 * CountSize + playerRecords.Length * MovementPacketWriter.MoveSize + npcs.Length * NpcSpawnPacketWriter.MoveSize);
        packet.WriteShort((short)playerRecords.Length);
        foreach (var record in playerRecords)
            packet.WriteBytes(record);

        packet.WriteShort((short)npcs.Length);
        foreach (var move in npcs)
            NpcSpawnPacketWriter.WriteMove(packet, move.UniqueId, move.X, move.Z, move.Y, move.Rate);

        return packet;
    }

    public static Packet Single(PlayerMove move) =>
        MovementPacketWriter.Move(move.CharacterId, move.X, move.Z, move.Y, move.Speed, move.Echo);

    public static Packet Single(NpcMove move) =>
        NpcSpawnPacketWriter.Move(move.UniqueId, move.X, move.Z, move.Y, move.Rate);
}
