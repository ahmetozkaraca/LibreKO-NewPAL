using System.Net;
using System.Net.Sockets;
using System.Numerics;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class PhantomClient(int characterId, Action<PhantomClient> onDisconnect) : IClient
{
    private const int FrameSubOpcodeOffset = 5;

    private long _packetsSent;
    private long _effectsSeen;
    private long _failsSeen;

    public Guid Id { get; } = Guid.NewGuid();
    public Socket Socket => throw new NotSupportedException("A phantom player has no socket.");
    public IPAddress? RemoteAddress => IPAddress.Loopback;
    public uint PacketSequenceId { get; set; }
    public uint SendSequenceId { get; set; }
    public int AccountId { get; set; }
    public int CharacterId { get; set; } = characterId;
    public bool ExpectedClose { get; set; }
    public bool IsCryptoEnabled => false;
    public bool IsConnected { get; private set; } = true;

    public long PacketsSent => Interlocked.Read(ref _packetsSent);
    public long EffectsSeen => Interlocked.Read(ref _effectsSeen);
    public long FailsSeen => Interlocked.Read(ref _failsSeen);

    public void EnableCrypto(BigInteger publicKey)
    {
    }

    public void EnableLoginCrypto(byte[] seedBytes)
    {
    }

    public Task SendPacket(Packet packet, CancellationToken ct = default)
    {
        Interlocked.Increment(ref _packetsSent);
        if (packet.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS)
            CountMagic(packet.GetFrame());
        return Task.CompletedTask;
    }

    private void CountMagic(byte[] frame)
    {
        if (frame.Length <= FrameSubOpcodeOffset) return;
        switch ((MagicProcessOpcode)frame[FrameSubOpcodeOffset])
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
        onDisconnect(this);
    }

    public PacketCipher? GetPacketCipher() => null;
}
