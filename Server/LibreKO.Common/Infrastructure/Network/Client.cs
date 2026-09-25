using Microsoft.Extensions.Logging;
using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Numerics;

namespace LibreKO.Common.Infrastructure.Network;

public interface IClient
{
    Guid Id { get; }
    Socket Socket { get; }
    IPAddress? RemoteAddress { get; }
    uint PacketSequenceId { get; set; }
    uint SendSequenceId { get; set; }
    int AccountId { get; set; }
    int CharacterId { get; set; }
    bool ExpectedClose { get; set; }
    bool IsCryptoEnabled { get; }
    bool IsConnected { get; }
    int QueuedPackets { get; }

    void EnableCrypto(BigInteger publicKey);
    void EnableLoginCrypto(byte[] seedBytes);
    Task SendPacket(Packet packet, CancellationToken ct = default);
    Task<Packet> ReceivePacket(CancellationToken ct = default);
    string? ExpiredDeadline();
    void Disconnect();
    PacketCipher? GetPacketCipher();
}

public enum ServerType { Login, Game }

public class Client(
    Socket socket, ServerType serverType, ILogger<Client> logger, ConnectionLimitsSettings limits, TimeProvider time,
    PacketSendPump? pump = null)
    : IClient, IDisposable
{
    public Guid Id { get; } = Guid.NewGuid();
    public Socket Socket { get; } = socket;
    public IPAddress? RemoteAddress { get; } = AddressOf(socket);
    public uint PacketSequenceId { get; set; }
    public uint SendSequenceId { get; set; }
    public int AccountId { get; set; } = 0;
    public int CharacterId { get; set; } = 0;
    public bool ExpectedClose { get; set; }
    public bool IsCryptoEnabled { get; private set; }
    public PacketCipher? GetPacketCipher() => packetCipher;

    public bool IsConnected
    {
        get
        {
            if (Volatile.Read(ref closeRequested) != 0 || Volatile.Read(ref disposed) != 0)
                return false;

            try
            {
                return Socket.Connected;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }
    }

    private const int SendTimeoutMs = 5000;
    private const int ReadBufferSize = 16 * 1024;
    private const long NoFrame = 0;
    private const int HeartbeatProbeLength = 16;

    private static readonly TimeSpan SendTimeout = TimeSpan.FromMilliseconds(SendTimeoutMs);

    private PacketCipher? packetCipher;
    private byte[]? loginSeedBytes;
    private readonly NetworkStream stream = new(socket);
    private readonly byte[] frameHeader = new byte[PacketProvider.FrameHeaderLength];
    private BufferedStream? readBuffer;
    private readonly PacketSendQueue sendQueue = new();
    private int writerStarted;
    private int closeRequested;
    private int disposed;

    private readonly long connectedAt = time.GetTimestamp();
    private long lastPacketAt = time.GetTimestamp();
    private long frameStartedAt;
    private long sendStartedAt;
    private Action? markFrameStarted;

    public void EnableCrypto(BigInteger publicKey)
    {
        packetCipher ??= new PacketCipher(publicKey);
        IsCryptoEnabled = true;
    }

    public void EnableLoginCrypto(byte[] seedBytes)
    {
        loginSeedBytes = seedBytes.ToArray();
        IsCryptoEnabled = true;
    }

    public int QueuedPackets => sendQueue.Count;

    public Task SendPacket(Packet packet, CancellationToken ct = default)
    {
        if (Volatile.Read(ref closeRequested) != 0 || Volatile.Read(ref disposed) != 0)
            return Task.CompletedTask;

        EnsureSendLoopStarted();

        if (!sendQueue.TryEnqueue(packet) && !sendQueue.IsCompleted)
        {
            logger.LogWarning("Send queue overflow ({Capacity} packets); disconnecting client {ClientId}", PacketSendQueue.Capacity, Id);
            Disconnect();
        }

        return Task.CompletedTask;
    }

    private void EnsureSendLoopStarted()
    {
        if (Interlocked.CompareExchange(ref writerStarted, 1, 0) == 0)
            _ = Task.Run(SendLoopAsync);
    }

    private async Task SendLoopAsync()
    {
        try
        {
            await sendQueue.DrainAsync(
                pump,
                () => Volatile.Read(ref closeRequested) != 0 || Volatile.Read(ref disposed) != 0,
                AppendFramedPacket,
                FlushBatchAsync);
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or OperationCanceledException)
        {
            Disconnect();
        }
    }

    private void AppendFramedPacket(ArrayBufferWriter<byte> batch, Packet packet)
    {
        if (logger.IsEnabled(LogLevel.Trace))
            logger.LogTrace("Sending packet 0x{Opcode:X2} ({OpcodeName}): {Packet}",
                packet.GetOpcode(), ResolveOpcodeName(packet.GetOpcode(), outbound: true, packet.GetLength()), Convert.ToHexString(packet.GetBytes()));

        if (packetCipher != null)
            SendSequenceId++;

        var packetToSend = packet;
        if (serverType == ServerType.Login
            && loginSeedBytes != null
            && packet.GetOpcode() != (byte)LoginOpcodes.LS_CRYPTION)
        {
            var protectedPayload = LoginSeedCipher.Protect(packet.GetBytes(), loginSeedBytes);
            packetToSend = Packet.Over(protectedPayload, 0, protectedPayload.Length);
        }

        PacketProvider.WriteFrame(batch, packetToSend, packetCipher, SendSequenceId);
        packet.Recycle();
    }

    private async ValueTask<bool> FlushBatchAsync(ReadOnlyMemory<byte> batch)
    {
        if (Volatile.Read(ref closeRequested) != 0 || Volatile.Read(ref disposed) != 0)
            return false;

        Volatile.Write(ref sendStartedAt, time.GetTimestamp());
        try
        {
            await stream.WriteAsync(batch);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Dropping send for disconnected client {ClientId}: {Reason}", Id, ex.Message);
            Disconnect();
            return false;
        }
        finally
        {
            Volatile.Write(ref sendStartedAt, NoFrame);
        }
    }

    public async Task<Packet> ReceivePacket(CancellationToken ct = default)
    {
        Volatile.Write(ref frameStartedAt, NoFrame);
        var (payload, length) = await PacketProvider.ReadPayload(
            readBuffer ??= new BufferedStream(stream, ReadBufferSize),
            frameHeader,
            markFrameStarted ??= MarkFrameStarted,
            ct);
        Volatile.Write(ref frameStartedAt, NoFrame);
        Volatile.Write(ref lastPacketAt, time.GetTimestamp());

        Packet packet;
        if (serverType == ServerType.Login && loginSeedBytes != null)
        {
            if (!LoginSeedCipher.LooksLikeProtectedPacket(payload.AsSpan(0, length)))
                throw new InvalidDataException("Unprotected packet after the login handshake.");

            packet = PacketProvider.UnwrapLoginSeedPacket(Packet.Over(payload, 0, length), loginSeedBytes);
        }
        else if (IsCryptoEnabled && packetCipher != null)
        {
            var previousSequenceId = PacketSequenceId;
            (packet, PacketSequenceId) = PacketProvider.DecryptClientPayload(payload, length, packetCipher);

            if (PacketSequenceId != previousSequenceId + 1)
                throw new InvalidDataException($"Invalid crypto sequence: expected {previousSequenceId + 1}, got {PacketSequenceId}");
        }
        else
        {
            packet = Packet.Over(payload, 0, length);
            PacketSequenceId = 0;
        }

        if (logger.IsEnabled(LogLevel.Trace))
            LogReceived(packet);

        return packet;
    }

    public string? ExpiredDeadline()
    {
        var now = time.GetTimestamp();
        var frameStarted = Volatile.Read(ref frameStartedAt);

        if (frameStarted != NoFrame && time.GetElapsedTime(frameStarted, now) > limits.PartialFrameTimeout)
            return $"packet still incomplete after {limits.PartialFrameTimeoutSeconds}s";

        var sendStarted = Volatile.Read(ref sendStartedAt);
        if (sendStarted != NoFrame && time.GetElapsedTime(sendStarted, now) > SendTimeout)
            return $"send stalled for {SendTimeoutMs}ms";

        if (AccountId == 0 && time.GetElapsedTime(connectedAt, now) > limits.LoginTimeout)
            return $"no login within {limits.LoginTimeoutSeconds}s";

        if (time.GetElapsedTime(Volatile.Read(ref lastPacketAt), now) > limits.IdleTimeout)
            return $"no packet for {limits.IdleTimeoutSeconds}s";

        return null;
    }

    private void MarkFrameStarted() => Volatile.Write(ref frameStartedAt, time.GetTimestamp());

    private void LogReceived(Packet packet)
    {
        var opcode = packet.GetOpcode();
        var opcodeName = ResolveOpcodeName(opcode, outbound: false, packet.GetLength());

        if (CarriesCredentials(opcode))
            logger.LogTrace("Received packet 0x{Opcode:X2} ({OpcodeName}): {Length} bytes withheld",
                opcode, opcodeName, packet.GetLength());
        else
            logger.LogTrace("Received packet 0x{Opcode:X2} ({OpcodeName}): {Packet}",
                opcode, opcodeName, Convert.ToHexString(packet.GetBytes()));
    }

    private bool CarriesCredentials(byte opcode) => serverType == ServerType.Login
        ? (LoginOpcodes)opcode is LoginOpcodes.LS_LOGIN or LoginOpcodes.LS_MGAME_LOGIN or LoginOpcodes.LS_OTP
        : (GameOpcodes)opcode is GameOpcodes.GS_LOGIN or GameOpcodes.GS_KICKOUT or GameOpcodes.GS_VIP_WAREHOUSE;

    private static IPAddress? AddressOf(Socket socket)
    {
        try
        {
            return socket.RemoteEndPoint is IPEndPoint endPoint
                ? endPoint.Address.IsIPv4MappedToIPv6 ? endPoint.Address.MapToIPv4() : endPoint.Address
                : null;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            return null;
        }
    }

    public void Disconnect()
    {
        if (Interlocked.Exchange(ref closeRequested, 1) != 0)
            return;

        sendQueue.Complete();
        CloseSocket();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        Interlocked.Exchange(ref closeRequested, 1);
        sendQueue.Complete();
        CloseSocket();
        readBuffer?.Dispose();
        stream.Dispose();
        GC.SuppressFinalize(this);
    }

    private string ResolveOpcodeName(byte opcode, bool outbound, int bodyLength)
    {
        if (serverType == ServerType.Login)
            return Enum.IsDefined(typeof(LoginOpcodes), (ushort)opcode)
                ? ((LoginOpcodes)opcode).ToString()
                : "Unknown";

        if (outbound && opcode == (byte)GameOpcodes.GS_CREATE_CHARACTER && bodyLength == HeartbeatProbeLength)
            return "GS_HEARTBEAT";

        return Enum.IsDefined(typeof(GameOpcodes), opcode)
            ? ((GameOpcodes)opcode).ToString()
            : "Unknown";
    }

    private void CloseSocket()
    {
        try
        {
            if (Socket.Connected)
                Socket.Shutdown(SocketShutdown.Both);
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            Socket.Close();
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
