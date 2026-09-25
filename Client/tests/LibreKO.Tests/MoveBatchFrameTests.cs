using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class MoveBatchFrameTests
{
    private const byte EchoMoving = 1;
    private const byte NpcMoveType = 1;

    private static Packet Batch(int players, int npcs)
    {
        var p = new Packet(GameOpcodes.GS_MOVE_BATCH);
        p.WriteShort((short)players);
        for (int i = 0; i < players; i++)
        {
            p.WriteInt(100 + i);
            p.WriteUShort((ushort)(10 * i));
            p.WriteUShort(20);
            p.WriteUShort(30);
            p.WriteShort(45);
            p.WriteByte(i == 0 ? MoveWire.EchoFinish : EchoMoving);
        }
        p.WriteShort((short)npcs);
        for (int i = 0; i < npcs; i++)
        {
            p.WriteByte(NpcMoveType);
            p.WriteInt(10_001 + i);
            p.WriteShort(50);
            p.WriteShort(60);
            p.WriteShort(70);
            p.WriteUShort(80);
        }
        return p;
    }

    [Fact]
    public void AMoveBatchIsDecodedIntoPlayerThenNpcMoves()
    {
        var frame = MoveBatchFrame.Decode(Batch(2, 1));

        Assert.Equal(3, frame.Count);
        Assert.Equal(100, frame.IdAt(0));
        Assert.Equal(new EntityMove(0f, 2f, 3f, 4.5f, false), frame.MoveAt(0));
        Assert.Equal(new EntityMove(1f, 2f, 3f, 4.5f, true), frame.MoveAt(1));
        Assert.Equal(10_001, frame.IdAt(2));
        Assert.Equal(new EntityMove(5f, 6f, 7f, 8f, true), frame.MoveAt(2));
        frame.Release();
    }

    [Fact]
    public void ABatchLargerThanTheFirstPoolBufferIsDecodedWhole()
    {
        var frame = MoveBatchFrame.Decode(Batch(300, 200));

        Assert.Equal(500, frame.Count);
        Assert.Equal(10_001 + 199, frame.IdAt(499));
        frame.Release();
    }

    [Fact]
    public void ATruncatedBatchKeepsOnlyItsCompleteEntries()
    {
        var p = new Packet(GameOpcodes.GS_MOVE_BATCH);
        p.WriteShort(1);
        p.WriteInt(100);
        p.WriteUShort(10);
        p.WriteUShort(20);
        p.WriteUShort(30);
        p.WriteShort(45);
        p.WriteByte(EchoMoving);
        p.WriteShort(1);
        p.WriteByte(NpcMoveType);
        p.WriteInt(10_001);

        var frame = MoveBatchFrame.Decode(p);

        Assert.Equal(1, frame.Count);
        Assert.Equal(100, frame.IdAt(0));
        frame.Release();
    }

    [Fact]
    public void ReleasingAPacketReturnsItsDecodedFrame()
    {
        var packet = Batch(1, 0);
        var frame = MoveBatchFrame.Decode(packet);
        packet.Decoded = frame;

        packet.Release();

        Assert.Null(packet.Decoded);
        Assert.Equal(0, frame.Count);
    }
}
