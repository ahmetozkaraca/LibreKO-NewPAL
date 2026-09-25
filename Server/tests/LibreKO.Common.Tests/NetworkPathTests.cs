using System.Buffers;
using System.Numerics;
using FluentAssertions;
using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Common.Tests;

public class NetworkPathTests
{
    private const int LengthKeyFactor = 157;
    private const int RollingSeed = 2157;
    private const int RollingFactor = 2171;
    private const int RollingShift = 8;
    private const int KeyLength = sizeof(ulong);
    private const ulong PrivateKey = 0x1207500120128966;
    private const int LargePayload = 5000;
    private const int SmallPayloads = 80;
    private const byte Opcode = 0x06;
    private const int Body = 0x01020304;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongWindow = TimeSpan.FromHours(1);

    [Fact]
    public void TheVectorisedCipherMatchesTheRetailByteByByteCipherForEveryLength()
    {
        var publicKey = new BigInteger(0x0BADC0FFEE123456UL);
        var cipher = new PacketCipher(publicKey);
        var random = new Random(42);
        foreach (var length in Enumerable.Range(0, SmallPayloads).Append(LargePayload))
        {
            var data = new byte[length];
            random.NextBytes(data);
            var expected = RetailEncrypt(data, (ulong)publicKey ^ PrivateKey);

            var actual = data.ToArray();
            cipher.EncryptInPlace(actual);

            actual.Should().Equal(expected, $"a {length} byte payload must encrypt like the retail client");
        }
    }

    [Fact]
    public void AReceivedPacketReadsStraightFromTheFrameBuffer()
    {
        byte[] payload = [0xFF, Opcode, 0x04, 0x03, 0x02, 0x01, 0xEE];

        var packet = Packet.Over(payload, 1, payload.Length - 2);

        packet.GetOpcode().Should().Be(Opcode);
        packet.GetLength().Should().Be(sizeof(int));
        packet.ReadInt().Should().Be(Body);
        packet.RemainingBytes.Should().Be(0);
    }

    [Fact]
    public void ARentedPacketFramesItsBytesAndGivesItsBufferBack()
    {
        var packet = Packet.Rented(GameOpcodes.GS_MOVE_BATCH, sizeof(int));
        packet.WriteInt(Body);
        var plain = new Packet(GameOpcodes.GS_MOVE_BATCH);
        plain.WriteInt(Body);
        var writer = new ArrayBufferWriter<byte>();

        PacketProvider.WriteFrame(writer, packet, packetCipher: null, sequenceId: 0);
        packet.Recycle();

        writer.WrittenSpan.ToArray().Should().Equal(plain.GetFrame());
        packet.GetLength().Should().Be(0, "a recycled packet no longer owns the pooled buffer");
    }

    [Fact]
    public async Task WithoutAPumpADrainSendsAsSoonAsPacketsArrive()
    {
        var queue = new PacketSendQueue();
        var flushed = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = queue.DrainAsync(null, () => false, Frame, batch =>
        {
            flushed.TrySetResult(batch.Length);
            return ValueTask.FromResult(true);
        });

        queue.TryEnqueue(MovePacket()).Should().BeTrue();

        (await flushed.Task.WaitAsync(ReadTimeout)).Should().Be(PacketProvider.FrameSizeOf(1 + sizeof(int)));
        queue.Complete();
        await drain.WaitAsync(ReadTimeout);
    }

    [Fact]
    public async Task WithAPumpEverythingQueuedBeforeTheBeatLeavesInOneWrite()
    {
        using var pump = new PacketSendPump(TimeProvider.System, LongWindow);
        var queue = new PacketSendQueue();
        var writes = new List<int>();
        var flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = queue.DrainAsync(pump, () => false, Frame, batch =>
        {
            writes.Add(batch.Length);
            flushed.TrySetResult();
            return ValueTask.FromResult(true);
        });

        for (var i = 0; i < 3; i++)
            queue.TryEnqueue(MovePacket()).Should().BeTrue();
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        writes.Should().BeEmpty("the drain waits for the shared beat instead of its own timer");

        pump.Beat();
        await flushed.Task.WaitAsync(ReadTimeout);

        writes.Should().Equal(3 * PacketProvider.FrameSizeOf(1 + sizeof(int)));
        queue.Complete();
        pump.Beat();
        await drain.WaitAsync(ReadTimeout);
    }

    [Fact]
    public void AQueueRefusesPacketsOnceFullOrCompleted()
    {
        var full = new PacketSendQueue();
        for (var i = 0; i < PacketSendQueue.Capacity; i++)
            full.TryEnqueue(MovePacket());

        full.TryEnqueue(MovePacket()).Should().BeFalse();
        full.Count.Should().Be(PacketSendQueue.Capacity);

        var closed = new PacketSendQueue();
        closed.Complete();
        closed.TryEnqueue(MovePacket()).Should().BeFalse();
        closed.IsCompleted.Should().BeTrue("a refusal after completion is a disconnect, not an overflow");
        full.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task ACompletedQueueEndsItsDrainEvenWhileWaitingForABeat()
    {
        using var pump = new PacketSendPump(TimeProvider.System, LongWindow);
        var queue = new PacketSendQueue();
        var drain = queue.DrainAsync(pump, () => false, Frame, _ => ValueTask.FromResult(true));
        queue.TryEnqueue(MovePacket());

        queue.Complete();
        pump.Dispose();

        await drain.WaitAsync(ReadTimeout);
    }

    private static void Frame(ArrayBufferWriter<byte> batch, Packet packet) =>
        PacketProvider.WriteFrame(batch, packet, packetCipher: null, sequenceId: 0);

    private static Packet MovePacket()
    {
        var packet = new Packet(GameOpcodes.GS_MOVE);
        packet.WriteInt(Body);
        return packet;
    }

    private static byte[] RetailEncrypt(byte[] data, ulong key)
    {
        var keyBytes = BitConverter.GetBytes(key);
        var result = data.ToArray();
        var lengthKey = (byte)(result.Length * LengthKeyFactor);
        var rolling = RollingSeed;
        for (var i = 0; i < result.Length; i++)
        {
            var rsk = (byte)(rolling >> RollingShift);
            result[i] = (byte)(result[i] ^ rsk ^ keyBytes[i % KeyLength] ^ lengthKey);
            unchecked { rolling *= RollingFactor; }
        }

        return result;
    }
}
