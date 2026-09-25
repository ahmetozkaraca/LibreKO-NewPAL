using System.Buffers;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class PhantomClient : IClient
{
    private const int OpcodeCount = byte.MaxValue + 1;

    private readonly Action<PhantomClient> _onDisconnect;
    private readonly PacketSendPump? _pump;
    private readonly PacketSendQueue? _queue;
    private readonly PacketCipher? _cipher;
    private int _writerStarted;
    private long _packetsSent;
    private long _effectsSeen;
    private long _failsSeen;
    private long _bytesSent;
    private long _overflows;
    private readonly long[] _bytesByOpcode = new long[OpcodeCount];

    public PhantomClient(int characterId, PhantomTransport transport, PacketSendPump? pump, Action<PhantomClient> onDisconnect)
    {
        CharacterId = characterId;
        _pump = pump;
        _onDisconnect = onDisconnect;
        if (transport == PhantomTransport.Counted)
            return;

        _queue = new PacketSendQueue();
        if (transport == PhantomTransport.Encrypted)
            _cipher = new PacketCipher(PacketCipher.GeneratePublicKey().Item2);
    }

    public Guid Id { get; } = Guid.NewGuid();
    public Socket Socket => throw new NotSupportedException("A phantom player has no socket.");
    public IPAddress? RemoteAddress => IPAddress.Loopback;
    public uint PacketSequenceId { get; set; }
    public uint SendSequenceId { get; set; }
    public int AccountId { get; set; }
    public int CharacterId { get; set; }
    public bool ExpectedClose { get; set; }
    public bool IsCryptoEnabled => _cipher != null;
    public bool IsConnected { get; private set; } = true;
    public int QueuedPackets => _queue?.Count ?? 0;

    public long PacketsSent => Interlocked.Read(ref _packetsSent);
    public long EffectsSeen => Interlocked.Read(ref _effectsSeen);
    public long FailsSeen => Interlocked.Read(ref _failsSeen);
    public long BytesSent => Interlocked.Read(ref _bytesSent);
    public long Overflows => Interlocked.Read(ref _overflows);

    public void AddBytesByOpcode(long[] totals)
    {
        for (var opcode = 0; opcode < OpcodeCount; opcode++)
            totals[opcode] += Interlocked.Read(ref _bytesByOpcode[opcode]);
    }

    public void EnableCrypto(BigInteger publicKey)
    {
    }

    public void EnableLoginCrypto(byte[] seedBytes)
    {
    }

    public Task SendPacket(Packet packet, CancellationToken ct = default)
    {
        if (!IsConnected)
            return Task.CompletedTask;

        Interlocked.Increment(ref _packetsSent);
        Interlocked.Add(ref _bytesByOpcode[packet.GetOpcode()], PacketProvider.FrameSizeOf(1 + packet.GetLength()));
        if (packet.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS)
            CountMagic(packet.Payload);
        else if (packet.GetOpcode() == (byte)GameOpcodes.GS_EFFECT_BATCH)
            Interlocked.Add(ref _effectsSeen, BinaryPrimitives.ReadUInt16LittleEndian(packet.Payload));

        if (_queue == null)
        {
            packet.Recycle();
            return Task.CompletedTask;
        }

        if (Interlocked.CompareExchange(ref _writerStarted, 1, 0) == 0)
            _ = Task.Run(() => _queue.DrainAsync(_pump, () => !IsConnected, Frame, Discard));

        if (!_queue.TryEnqueue(packet) && !_queue.IsCompleted)
        {
            Interlocked.Increment(ref _overflows);
            Disconnect();
        }

        return Task.CompletedTask;
    }

    private void Frame(ArrayBufferWriter<byte> batch, Packet packet)
    {
        if (_cipher != null)
            SendSequenceId++;
        PacketProvider.WriteFrame(batch, packet, _cipher, SendSequenceId);
        packet.Recycle();
    }

    private ValueTask<bool> Discard(ReadOnlyMemory<byte> batch)
    {
        Interlocked.Add(ref _bytesSent, batch.Length);
        return ValueTask.FromResult(true);
    }

    private void CountMagic(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty) return;
        switch ((MagicProcessOpcode)payload[0])
        {
            case MagicProcessOpcode.Effecting:
                Interlocked.Increment(ref _effectsSeen);
                break;
            case MagicProcessOpcode.Fail:
                Interlocked.Increment(ref _failsSeen);
                break;
        }
    }

    public Task<Packet> ReceivePacket(CancellationToken ct = default) =>
        Task.FromException<Packet>(new NotSupportedException("A phantom player never sends."));

    public string? ExpiredDeadline() => null;

    public void Disconnect()
    {
        if (!IsConnected) return;
        IsConnected = false;
        _queue?.Complete();
        _onDisconnect(this);
    }

    public PacketCipher? GetPacketCipher() => _cipher;
}
