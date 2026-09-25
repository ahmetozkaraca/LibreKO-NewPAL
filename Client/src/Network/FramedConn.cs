using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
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

    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private CancellationTokenSource? _cts;
    private readonly object _sendLock = new();
    private Channel<byte[]>? _outgoing;
    private Task? _writer;

    private const int ConnectTimeoutMs = 5000;
    private const int FlushOnCloseMs = 500;
    private const int FramePrefixLength = 4;
    private const int ReceiveBufferLength = 64 * 1024;
    private const int SendBufferLength = 16 * 1024;

    public readonly ConcurrentQueue<Packet> Incoming = new();
    public volatile bool Connected;
    public volatile bool ConnectFailed;
    public volatile string? LastError;

    public void Connect(string host, int port)
    {
        Close();
        while (Incoming.TryDequeue(out var stale)) stale.Release();
        ResetProtocolState();
        ConnectFailed = false;
        LastError = null;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() =>
        {
            var tcp = new TcpClient();
            try
            {
                if (!tcp.ConnectAsync(host, port).Wait(ConnectTimeoutMs, ct))
                {
                    LastError = $"connection to {host}:{port} timed out";
                    ConnectFailed = true;
                    try { tcp.Close(); } catch { }
                    return;
                }
                _tcp = tcp;
                _stream = tcp.GetStream();
                var outgoing = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
                _outgoing = outgoing;
                _writer = Task.Run(() => WriteLoopAsync(_stream, outgoing.Reader));
                Connected = true;
                ReceiveLoop(ct);
            }
            catch (Exception e)
            {
                LastError = (e.InnerException ?? e).Message;
                ConnectFailed = true;
                Connected = false;
                try { tcp.Close(); } catch { }
            }
        }, ct);
    }

    public void Send(Packet packet)
    {
        var outgoing = _outgoing;
        if (outgoing == null || !Connected) return;
        lock (_sendLock)
            outgoing.Writer.TryWrite(Frame(TransformOutgoing(packet.GetBytes())));
    }

    public static byte[] Frame(byte[] body)
    {
        var frame = new byte[FramePrefixLength + body.Length + Tail.Length];
        Header.CopyTo(frame, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(Header.Length), (ushort)body.Length);
        body.CopyTo(frame.AsSpan(FramePrefixLength));
        Tail.CopyTo(frame, FramePrefixLength + body.Length);
        return frame;
    }

    private async Task WriteLoopAsync(Stream stream, ChannelReader<byte[]> frames)
    {
        var buffer = new MemoryStream(SendBufferLength);
        try
        {
            while (await frames.WaitToReadAsync())
            {
                buffer.SetLength(0);
                while (frames.TryRead(out var frame))
                    buffer.Write(frame, 0, frame.Length);
                await stream.WriteAsync(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
                await stream.FlushAsync();
            }
        }
        catch (Exception e)
        {
            LastError = e.Message;
            Connected = false;
        }
    }

    private void ReceiveLoop(CancellationToken ct)
    {
        var prefix = new byte[FramePrefixLength];
        try
        {
            var s = new BufferedStream(_stream!, ReceiveBufferLength);
            while (!ct.IsCancellationRequested && Connected)
            {
                s.ReadExactly(prefix);
                if (prefix[0] != Header[0] || prefix[1] != Header[1])
                    throw new InvalidOperationException($"bad header {prefix[0]:X2}{prefix[1]:X2}");

                int len = BinaryPrimitives.ReadUInt16LittleEndian(prefix.AsSpan(Header.Length));
                var packet = ReadFrame(s, len);
                if (packet != null) Incoming.Enqueue(packet);
            }
        }
        catch (Exception e)
        {
            if (!ct.IsCancellationRequested)
                LastError = e.Message;
        }
        finally
        {
            Connected = false;
        }
    }

    private Packet? ReadFrame(Stream s, int length)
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
            var built = BuildIncoming(raw);
            if (!ReferenceEquals(built, raw)) raw.Release();
            return built;
        }
        catch
        {
            raw.Release();
            throw;
        }
    }

    protected virtual byte[] TransformOutgoing(byte[] body) => body;

    protected virtual void ResetProtocolState() { }

    protected virtual Packet? BuildIncoming(Packet raw) => raw;

    public void Close()
    {
        Connected = false;
        _outgoing?.Writer.TryComplete();
        try { _writer?.Wait(FlushOnCloseMs); } catch { }
        try { _cts?.Cancel(); } catch { }
        try { _stream?.Dispose(); } catch { }
        try { _tcp?.Close(); } catch { }
        _outgoing = null;
        _writer = null;
        _stream = null;
        _tcp = null;
    }
}
