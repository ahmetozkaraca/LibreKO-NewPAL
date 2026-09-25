using System.Buffers;
using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class PacketTests
{
    private const int CompressibleLength = 2000;

    private static Packet Sample()
    {
        var p = new Packet(GameOpcodes.GS_CHAT);
        p.WriteByte(0xAB);
        p.WriteShort(-1234);
        p.WriteUShort(54321);
        p.WriteInt(-123456789);
        p.WriteUInt(3000000000);
        p.WriteLong(-1234567890123L);
        p.WriteULong(12345678901234567890UL);
        p.WriteFloat(3.5f);
        p.WriteString("ascii");
        p.WriteSByteString("short");
        p.WriteUtf8String("ğüş");
        p.WriteBytes(new byte[] { 1, 2, 3 });
        return p;
    }

    private static void AssertSample(Packet p)
    {
        Assert.Equal((byte)GameOpcodes.GS_CHAT, p.GetOpcode());
        Assert.Equal(0xAB, p.ReadByte());
        Assert.Equal(-1234, p.ReadShort());
        Assert.Equal(54321, p.ReadUShort());
        Assert.Equal(-123456789, p.ReadInt());
        Assert.Equal(3000000000, p.ReadUInt());
        Assert.Equal(-1234567890123L, p.ReadLong());
        Assert.Equal(12345678901234567890UL, p.ReadULong());
        Assert.Equal(3.5f, p.ReadFloat());
        Assert.Equal("ascii", p.ReadString());
        Assert.Equal("short", p.ReadSByteString());
        Assert.Equal("ğüş", p.ReadUtf8String());
        Assert.Equal(new byte[] { 1, 2, 3 }, p.ReadBytes(3));
        Assert.Equal(0, p.RemainingBytes);
    }

    private static Packet PooledCopy(Packet source)
    {
        var bytes = source.GetBytes();
        var rented = ArrayPool<byte>.Shared.Rent(bytes.Length);
        bytes.CopyTo(rented, 0);
        return Packet.WrapPooled(rented, bytes.Length);
    }

    [Fact]
    public void WrittenValuesReadBackInOrder() => AssertSample(Sample());

    [Fact]
    public void AWrappedFrameReadsWithoutCopying()
    {
        var frame = Sample().GetBytes();

        AssertSample(Packet.Wrap(frame, frame.Length));
    }

    [Fact]
    public void APooledFrameReadsLikeAnyOther() => AssertSample(PooledCopy(Sample()));

    [Fact]
    public void ReleasingTwiceIsHarmlessAndEmptiesThePacket()
    {
        var p = PooledCopy(Sample());

        p.Release();
        p.Release();

        Assert.Equal(0, p.GetLength());
        Assert.Throws<InvalidDataException>(() => p.ReadByte());
    }

    [Fact]
    public void ReleasingAnOwnedPacketKeepsItsData()
    {
        var p = Sample();
        p.Release();

        AssertSample(p);
    }

    [Fact]
    public void PeekingDoesNotMoveTheReadPosition()
    {
        var p = new Packet(GameOpcodes.GS_ATTACK);
        p.WriteByte(9);
        p.WriteInt(77);

        Assert.True(p.TryPeekByte(0, out byte first));
        Assert.True(p.TryPeekInt(1, out int id));
        Assert.False(p.TryPeekInt(2, out _));
        Assert.False(p.TryPeekByte(5, out _));
        Assert.Equal(9, first);
        Assert.Equal(77, id);
        Assert.Equal(5, p.RemainingBytes);
    }

    [Fact]
    public void SkippingStopsAtTheEndWithoutCopying()
    {
        var p = new Packet(GameOpcodes.GS_ATTACK);
        p.WriteInt(1);
        p.WriteInt(2);

        p.Skip(sizeof(int));
        Assert.Equal(2, p.ReadInt());
        p.Skip(sizeof(int));
        Assert.Equal(0, p.RemainingBytes);
    }

    [Fact]
    public void AFramedSendCarriesHeaderLengthBodyAndTail()
    {
        var frame = FramedConn.Frame([7, 8, 9]);

        Assert.Equal(new byte[] { 0xAA, 0x55, 3, 0, 7, 8, 9, 0x55, 0xAA }, frame);
    }

    [Fact]
    public void ReadingPastTheEndThrows()
    {
        var p = new Packet(GameOpcodes.GS_ATTACK);
        p.WriteShort(1);

        Assert.Throws<InvalidDataException>(() => p.ReadInt());
    }

    [Fact]
    public void ACompressedPacketDecompressesToTheOriginal()
    {
        var original = new Packet(GameOpcodes.GS_REQ_NPCIN);
        for (int i = 0; i < CompressibleLength / sizeof(int); i++) original.WriteInt(i % 7);
        var compressed = original.CompressIfNeeded();
        Assert.Equal((byte)GameOpcodes.GS_COMPRESS_PACKET, compressed.GetOpcode());

        var restored = Packet.Decompress(PooledCopy(compressed));

        Assert.NotNull(restored);
        Assert.Equal(original.GetBytes(), restored.GetBytes());
        restored.Release();
    }

    [Fact]
    public void ACorruptedCompressedPacketIsRejected()
    {
        var original = new Packet(GameOpcodes.GS_REQ_NPCIN);
        for (int i = 0; i < CompressibleLength / sizeof(int); i++) original.WriteInt(i % 7);
        var bytes = original.CompressIfNeeded().GetBytes();
        bytes[^1] ^= 0xFF;

        Assert.Null(Packet.Decompress(Packet.Wrap(bytes, bytes.Length)));
    }
}
