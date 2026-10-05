using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace LibreKO.Network;

public class FramedConn
{
    private static readonly byte[] Header = { 0xAA, 0x55 };
    private static readonly byte[] Tail = { 0x55, 0xAA };

    private const int ConnectTimeoutMs = 5000;
    private const int FlushOnCloseMs = 500;
    private const int FramePrefixLength = 4;
    private const int ReceiveBufferLength = 64 * 1024;
    private const int SendBufferLength = 16 * 1024;
    private const string ReceiveThreadName = "net-receive";

    private static readonly WireProtocol Plain = new();

    private Session? _session;

    public bool Connected => _session?.Connected ?? false;

    public bool ConnectFailed => _session?.ConnectFailed ?? false;

    public string? LastError
    {
        get => _session?.Error;
        set
        {
            if (_session != null) _session.Error = value;
        }
    }

    public void Connect(string host, int port)
    {
        var previous = _session;
        previous?.Close(waitForFlush: false);
        previous?.Discard();
        var session = new Session(NewProtocol(), host, port);
        _session = session;
        session.Start();
    }

    public bool TryReceive([NotNullWhen(true)] out Packet? packet)
    {
        packet = null;
        return _session is { } session && session.Incoming.TryDequeue(out packet);
    }

    public void Send(Packet packet) => _session?.Send(packet);

    public void Close() => _session?.Close(waitForFlush: false);

    public void CloseAndFlush() => _session?.Close(waitForFlush: true);

    public static byte[] Frame(byte[] body)
    {
        var frame = new byte[FramePrefixLength + body.Length + Tail.Length];
        WritePrefix(frame, body.Length);
        body.CopyTo(frame.AsSpan(FramePrefixLength));
        Tail.CopyTo(frame, FramePrefixLength + body.Length);
        return frame;
    }

    public static byte[] Frame(Packet packet)
    {
        int length = packet.WireLength;
        var frame = new byte[FramePrefixLength + length + Tail.Length];
        WritePrefix(frame, length);
        packet.CopyWireTo(frame.AsSpan(FramePrefixLength, length));
        Tail.CopyTo(frame, FramePrefixLength + length);
        return frame;
    }

    private static void WritePrefix(byte[] frame, int length)
    {
        Header.CopyTo(frame, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(Header.Length), (ushort)length);
    }

    protected class WireProtocol
    {
        public virtual bool TransformsOutgoing => false;

        public virtual byte[] TransformOutgoing(byte[] body) => body;

        public virtual Packet? BuildIncoming(Packet raw) => raw;
    }

    protected virtual WireProtocol NewProtocol() => Plain;

    protected WireProtocol? CurrentProtocol => _session?.Protocol;

    private static byte[] Encode(Packet packet, WireProtocol protocol) =>
        protocol.TransformsOutgoing ? Frame(protocol.TransformOutgoing(packet.GetBytes())) : Frame(packet);

    private static Packet? ReadFrame(Stream s, int length, WireProtocol protocol)
    {
        var frame = ArrayPool<byte>.Shared.Rent(length + Tail.Length);
        try
        {
            s.ReadExactly(frame, 0, length + Tail.Length);
            if (frame[length] != Tail[0] || frame[length + 1] != Tail[1])
                throw new InvalidOperationException($"bad tail {frame[length]:X2}{frame[length + 1]:X2}");
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(frame);
            throw;
        }

        if (length == 0)
        {
            ArrayPool<byte>.Shared.Return(frame);
            return null;
        }

        var raw = Packet.WrapPooled(frame, length);
        try
        {
            var built = protocol.BuildIncoming(raw);
            if (!ReferenceEquals(built, raw)) raw.Release();
            return built;
        }
        catch
        {
            raw.Release();
            throw;
        }
    }

    private sealed class Session
    {
        private readonly string _host;
        private readonly int _port;
        private readonly CancellationTokenSource _cts = new();
        private readonly Channel<byte[]> _outgoing =
            Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        private readonly object _gate = new();
        private TcpClient? _tcp;
        private Task? _writer;
        private volatile bool _closed;

        public readonly ConcurrentQueue<Packet> Incoming = new();
        public volatile bool Connected;
        public volatile bool ConnectFailed;
        public volatile string? Error;

        public WireProtocol Protocol { get; }

        public Session(WireProtocol protocol, string host, int port)
        {
            Protocol = protocol;
            _host = host;
            _port = port;
        }

        public void Start() => new Thread(Run) { IsBackground = true, Name = ReceiveThreadName }.Start();

        public void Send(Packet packet)
        {
            if (Connected) _outgoing.Writer.TryWrite(Encode(packet, Protocol));
        }

        public void Close(bool waitForFlush)
        {
            Task? writer;
            lock (_gate)
            {
                if (_closed) return;
                _closed = true;
                Connected = false;
                writer = _writer;
            }
            _outgoing.Writer.TryComplete();
            _cts.Cancel();
            if (writer == null) return;
            if (waitForFlush)
            {
                try { writer.Wait(FlushOnCloseMs); } catch { }
                Shutdown();
                return;
            }
            writer.WaitAsync(TimeSpan.FromMilliseconds(FlushOnCloseMs))
                .ContinueWith(_ => Shutdown(), TaskScheduler.Default);
        }

        public void Discard()
        {
            while (Incoming.TryDequeue(out var stale)) stale.Release();
        }

        private void Shutdown()
        {
            try { _tcp?.Dispose(); } catch { }
        }

        private void Run()
        {
            var tcp = new TcpClient { NoDelay = true };
            NetworkStream stream;
            try
            {
                if (!tcp.ConnectAsync(_host, _port).Wait(ConnectTimeoutMs, _cts.Token))
                    throw new TimeoutException($"connection to {_host}:{_port} timed out");
                lock (_gate)
                {
                    if (_closed)
                    {
                        tcp.Dispose();
                        return;
                    }
                    _tcp = tcp;
                    stream = tcp.GetStream();
                    var opened = stream;
                    _writer = Task.Run(() => WriteLoopAsync(opened));
                    Connected = true;
                }
            }
            catch (Exception e)
            {
                if (!_closed)
                {
                    var cause = e.InnerException ?? e;
                    Diag.Step("net connect failed", $"{_host}:{_port} {cause.Message}");
                    Error = ConnectErrorText(cause);
                    ConnectFailed = true;
                }
                try { tcp.Dispose(); } catch { }
                return;
            }
            ReceiveLoop(stream);
        }

        private static string ConnectErrorText(Exception cause) => cause is SocketException se
            ? se.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => "The server refused the connection. It may be offline.",
                SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => "The server address could not be found.",
                SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.NetworkDown => "The server cannot be reached from this network.",
                SocketError.TimedOut => "The connection timed out.",
                _ => cause.Message,
            }
            : cause.Message;

        private void ReceiveLoop(Stream stream)
        {
            var prefix = new byte[FramePrefixLength];
            try
            {
                var s = new BufferedStream(stream, ReceiveBufferLength);
                while (!_closed)
                {
                    s.ReadExactly(prefix);
                    if (prefix[0] != Header[0] || prefix[1] != Header[1])
                        throw new InvalidOperationException($"bad header {prefix[0]:X2}{prefix[1]:X2}");

                    int len = BinaryPrimitives.ReadUInt16LittleEndian(prefix.AsSpan(Header.Length));
                    var packet = ReadFrame(s, len, Protocol);
                    if (packet == null) continue;
                    if (_closed)
                    {
                        packet.Release();
                        break;
                    }
                    Incoming.Enqueue(packet);
                }
            }
            catch (Exception e)
            {
                if (!_closed) Error = e.Message;
            }
            finally
            {
                Connected = false;
                _outgoing.Writer.TryComplete();
            }
        }

        private async Task WriteLoopAsync(Stream stream)
        {
            var buffer = new MemoryStream(SendBufferLength);
            var frames = _outgoing.Reader;
            try
            {
                while (await frames.WaitToReadAsync())
                {
                    buffer.SetLength(0);
                    while (frames.TryRead(out var frame))
                        buffer.Write(frame, 0, frame.Length);
                    await stream.WriteAsync(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
                    await stream.FlushAsync();
                    if (buffer.Capacity > SendBufferLength) buffer = new MemoryStream(SendBufferLength);
                }
            }
            catch (Exception e)
            {
                if (!_closed) Error = e.Message;
                Connected = false;
            }
        }
    }
}
