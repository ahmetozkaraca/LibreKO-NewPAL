using System.Buffers;
using System.Buffers.Binary;
using System.Net;
using System.Numerics;
using System.Net.Sockets;
using FluentAssertions;
using LibreKO.Common.Infrastructure.Network;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibreKO.Common.Tests;

public class PacketFrameTests
{
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void APacketIsFramedOnceAndTheFrameIsShared()
    {
        var packet = Move(7);

        var first = packet.GetFrame();

        packet.GetFrame().Should().BeSameAs(first);
        PacketProvider.WrapPacket(packet).Should().BeSameAs(first, "a plain game stream needs nothing per recipient");
        first.Should().Equal(ExpectedFrame(packet));
    }

    [Fact]
    public void WritingAfterFramingFramesTheNewBytes()
    {
        var packet = Move(7);
        var before = packet.GetFrame();

        packet.WriteByte(0x42);
        var after = packet.GetFrame();

        after.Should().NotBeSameAs(before);
        after.Should().Equal(ExpectedFrame(packet));
        before.Should().Equal(ExpectedFrame(Move(7)), "a frame already handed out is never rewritten");
    }

    [Fact]
    public void AnEncryptedRecipientStillGetsItsOwnSequencedFrame()
    {
        var cipher = new PacketCipher(new BigInteger(123456789));
        var packet = Move(7);

        var first = PacketProvider.WrapPacket(packet, cipher, sequenceId: 1);
        var second = PacketProvider.WrapPacket(packet, cipher, sequenceId: 2);

        first.Should().NotBeSameAs(packet.GetFrame());
        first.Should().NotEqual(second);
    }

    [Fact]
    public void WritingAFrameInPlaceMatchesTheAllocatingWrapper()
    {
        var cipher = new PacketCipher(new BigInteger(987654321));
        var packet = Move(7);
        var writer = new ArrayBufferWriter<byte>();

        PacketProvider.WriteFrame(writer, packet, cipher, sequenceId: 3);
        PacketProvider.WriteFrame(writer, packet, packetCipher: null, sequenceId: 0);

        writer.WrittenSpan.ToArray().Should().Equal(
            [.. PacketProvider.WrapPacket(packet, cipher, sequenceId: 3), .. packet.GetFrame()]);
    }

    [Fact]
    public void AnEncryptedFrameWrittenInPlaceDecryptsBackToThePacket()
    {
        var cipher = new PacketCipher(new BigInteger(55555));
        var packet = Move(9);
        var writer = new ArrayBufferWriter<byte>();
        PacketProvider.WriteFrame(writer, packet, cipher, sequenceId: 12);
        var frame = writer.WrittenSpan;
        var body = frame[(Packet.Header.Length + sizeof(short))..^Packet.Tail.Length].ToArray();
        var wrapped = new Packet(body[0]);
        wrapped.WriteBytes(body[1..]);

        var (unwrapped, sequence) = PacketProvider.UnwrapPacket(wrapped, encrypted: true, cipher, asClient: true);

        sequence.Should().Be(12u);
        unwrapped.GetBytes().Should().Equal(packet.GetBytes());
    }

    [Fact]
    public async Task ASendQueueFramesEverythingQueuedIntoOneWriteAndCountsWhatWaits()
    {
        var queue = new PacketSendQueue();
        var packet = Move(3);
        queue.TryEnqueue(packet).Should().BeTrue();
        queue.TryEnqueue(packet).Should().BeTrue();
        queue.Count.Should().Be(2);
        var writes = new List<int>();

        var drain = queue.DrainAsync(
            TimeSpan.Zero,
            TimeProvider.System,
            () => false,
            (batch, queued) => PacketProvider.WriteFrame(batch, queued, packetCipher: null, sequenceId: 0),
            batch =>
            {
                writes.Add(batch.Length);
                queue.Complete();
                return Task.FromResult(true);
            });
        await drain.WaitAsync(ReadTimeout);

        writes.Should().Equal(2 * packet.GetFrame().Length);
        queue.Count.Should().Be(0);
    }

    [Fact]
    public void AFullSendQueueRefusesMorePackets()
    {
        var queue = new PacketSendQueue();
        var packet = Move(4);
        for (var i = 0; i < PacketSendQueue.Capacity; i++)
            queue.TryEnqueue(packet).Should().BeTrue();

        queue.TryEnqueue(packet).Should().BeFalse();
    }

    [Fact]
    public void ATokenBucketRefillsAtItsRateUpToItsCapacity()
    {
        var clock = new ManualClock();
        var bucket = new TokenBucket(new TokenRate(2, 1), clock.GetTimestamp());

        bucket.TryTake(clock.GetTimestamp(), clock).Should().BeTrue();
        bucket.TryTake(clock.GetTimestamp(), clock).Should().BeTrue();
        bucket.TryTake(clock.GetTimestamp(), clock).Should().BeFalse();

        clock.Advance(TimeSpan.FromSeconds(10));
        bucket.TryTake(clock.GetTimestamp(), clock).Should().BeTrue();
        bucket.TryTake(clock.GetTimestamp(), clock).Should().BeTrue();
        bucket.TryTake(clock.GetTimestamp(), clock).Should().BeFalse();
    }

    [Fact]
    public async Task EveryRecipientReadsTheSameBytesFromOneSharedPacket()
    {
        using var a = await ConnectAsync();
        using var b = await ConnectAsync();
        var packet = Move(9);

        await a.Client.SendPacket(packet);
        await b.Client.SendPacket(packet);

        var expected = packet.GetFrame();
        (await a.ReadAsync(expected.Length)).Should().Equal(expected);
        (await b.ReadAsync(expected.Length)).Should().Equal(expected);
    }

    [Fact]
    public async Task ASharedFrameOutlivesARecipientThatDropsWhileAnotherIsStillQueued()
    {
        const int Queued = 64;
        using var slow = await ConnectAsync();
        using var dropped = await ConnectAsync();
        var packet = Move(11);

        for (var i = 0; i < Queued; i++)
        {
            await slow.Client.SendPacket(packet);
            await dropped.Client.SendPacket(packet);
        }

        dropped.Client.Dispose();
        GC.Collect();
        GC.WaitForPendingFinalizers();

        var expected = packet.GetFrame();
        var received = await slow.ReadAsync(expected.Length * Queued);
        for (var i = 0; i < Queued; i++)
            received.AsSpan(i * expected.Length, expected.Length).ToArray().Should().Equal(expected);
    }

    private static Packet Move(int characterId)
    {
        var packet = new Packet(GameOpcodes.GS_MOVE);
        packet.WriteInt(characterId);
        packet.WriteUShort(100);
        packet.WriteUShort(200);
        packet.WriteUShort(0);
        packet.WriteShort(45);
        packet.WriteByte(1);
        return packet;
    }

    private static byte[] ExpectedFrame(Packet packet)
    {
        var payload = packet.GetBytes();
        var frame = new byte[Packet.Header.Length + sizeof(short) + payload.Length + Packet.Tail.Length];
        Packet.Header.CopyTo(frame, 0);
        BinaryPrimitives.WriteInt16LittleEndian(frame.AsSpan(Packet.Header.Length), (short)payload.Length);
        payload.CopyTo(frame, Packet.Header.Length + sizeof(short));
        Packet.Tail.CopyTo(frame, frame.Length - Packet.Tail.Length);
        return frame;
    }

    private sealed class Connection : IDisposable
    {
        public required Client Client { get; init; }
        public required TcpClient Peer { get; init; }
        public required TcpListener Listener { get; init; }

        public async Task<byte[]> ReadAsync(int count)
        {
            var buffer = new byte[count];
            using var timeout = new CancellationTokenSource(ReadTimeout);
            await Peer.GetStream().ReadExactlyAsync(buffer, timeout.Token);
            return buffer;
        }

        public void Dispose()
        {
            Client.Dispose();
            Peer.Dispose();
            Listener.Stop();
        }
    }

    private static async Task<Connection> ConnectAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var peer = new TcpClient(AddressFamily.InterNetwork);
        var connect = peer.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        var socket = await listener.AcceptSocketAsync();
        await connect;

        return new Connection
        {
            Client = new Client(socket, ServerType.Game, NullLogger<Client>.Instance, new ConnectionLimitsSettings(), TimeProvider.System),
            Peer = peer,
            Listener = listener,
        };
    }
}
