using System.Net;
using System.Net.Sockets;
using System.Numerics;
using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.World;

public sealed class PhantomClient(int characterId, Action<PhantomClient> onDisconnect) : IClient
{
    private long _packetsSent;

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

    public void EnableCrypto(BigInteger publicKey)
    {
    }

    public void EnableLoginCrypto(byte[] seedBytes)
    {
    }

    public Task SendPacket(Packet packet, CancellationToken ct = default)
    {
        Interlocked.Increment(ref _packetsSent);
        return Task.CompletedTask;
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
