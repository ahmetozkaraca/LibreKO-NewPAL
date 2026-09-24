using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class MoveBatchReaderTests
{
    private const int PlayerEntryBytes = sizeof(int) + 3 * sizeof(ushort) + sizeof(short) + sizeof(byte);
    private const int NpcEntryBytes = sizeof(byte) + sizeof(int) + 3 * sizeof(short) + sizeof(ushort);
    private const byte NpcMoveType = 1;
    private const byte EchoMoving = 1;

    private static void WritePlayer(Packet p, int id)
    {
        p.WriteInt(id);
        p.WriteUShort(10);
        p.WriteUShort(20);
        p.WriteUShort(30);
        p.WriteShort(45);
        p.WriteByte(EchoMoving);
    }

    private static void WriteNpc(Packet p, int id)
    {
        p.WriteByte(NpcMoveType);
        p.WriteInt(id);
        p.WriteShort(10);
        p.WriteShort(20);
        p.WriteShort(30);
        p.WriteUShort(40);
    }

    private static Packet Batch(int[] players, int[] npcs)
    {
        var p = new Packet(GameOpcodes.GS_MOVE_BATCH);
        p.WriteShort((short)players.Length);
        foreach (int id in players) WritePlayer(p, id);
        p.WriteShort((short)npcs.Length);
        foreach (int id in npcs) WriteNpc(p, id);
        return p;
    }

    private static Action<Packet> ReadPlayer(List<string> seen) => p =>
    {
        int id = p.ReadInt();
        p.ReadUShort(); p.ReadUShort(); p.ReadUShort(); p.ReadShort(); p.ReadByte();
        seen.Add($"player {id}");
    };

    private static Action<Packet> ReadNpc(List<string> seen) => p =>
    {
        p.ReadByte();
        int id = p.ReadInt();
        p.ReadShort(); p.ReadShort(); p.ReadShort(); p.ReadUShort();
        seen.Add($"npc {id}");
    };

    [Fact]
    public void EveryEntryIsReadInPlaceInWireOrder()
    {
        var batch = Batch([7, 8], [10_001, 10_002]);
        var seen = new List<string>();

        MoveBatchReader.ForEachEntry(batch, PlayerEntryBytes, ReadPlayer(seen));
        MoveBatchReader.ForEachEntry(batch, NpcEntryBytes, ReadNpc(seen));

        Assert.Equal(["player 7", "player 8", "npc 10001", "npc 10002"], seen);
        Assert.Equal(0, batch.RemainingBytes);
    }

    [Fact]
    public void ATruncatedBatchStopsAfterTheLastWholeEntry()
    {
        var batch = new Packet(GameOpcodes.GS_MOVE_BATCH);
        batch.WriteShort(3);
        WritePlayer(batch, 7);
        WritePlayer(batch, 8);
        batch.WriteInt(9);
        var seen = new List<string>();

        MoveBatchReader.ForEachEntry(batch, PlayerEntryBytes, ReadPlayer(seen));

        Assert.Equal(["player 7", "player 8"], seen);
    }

    [Fact]
    public void AnEmptyBatchReadsNothing()
    {
        var seen = new List<string>();

        MoveBatchReader.ForEachEntry(new Packet(GameOpcodes.GS_MOVE_BATCH), PlayerEntryBytes, ReadPlayer(seen));

        Assert.Empty(seen);
    }

    [Fact]
    public void AnEntryReaderThatDoesNotMatchTheLayoutFailsInsteadOfDrifting()
    {
        var batch = Batch([7, 8], []);

        Assert.Throws<InvalidDataException>(() =>
            MoveBatchReader.ForEachEntry(batch, PlayerEntryBytes, p => p.ReadInt()));
    }
}
