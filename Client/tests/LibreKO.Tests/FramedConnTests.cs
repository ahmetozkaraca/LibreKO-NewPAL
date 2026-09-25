using System.Net;
using System.Net.Sockets;
using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class FramedConnTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    private static TcpListener Listen()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    private static int PortOf(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;

    private static void WaitFor(Func<bool> condition) => Assert.True(SpinWait.SpinUntil(condition, Patience));

    [Fact]
    public void AFrameFromTheServerArrivesAsAPacket()
    {
        using var listener = Listen();
        var conn = new FramedConn();
        conn.Connect(IPAddress.Loopback.ToString(), PortOf(listener));
        using var server = listener.AcceptTcpClient();
        server.GetStream().Write(FramedConn.Frame([7, 8, 9]));

        Packet? packet = null;
        WaitFor(() => conn.TryReceive(out packet));

        Assert.Equal(7, packet!.GetOpcode());
        Assert.Equal(2, packet.RemainingBytes);
        conn.Close();
    }

    [Fact]
    public void ASentPacketReachesTheServerFramed()
    {
        using var listener = Listen();
        var conn = new FramedConn();
        conn.Connect(IPAddress.Loopback.ToString(), PortOf(listener));
        using var server = listener.AcceptTcpClient();
        WaitFor(() => conn.Connected);

        var packet = new Packet(GameOpcodes.GS_PING);
        packet.WriteShort(0x0102);
        conn.Send(packet);

        var expected = FramedConn.Frame(packet.GetBytes());
        var received = new byte[expected.Length];
        server.GetStream().ReadExactly(received);
        Assert.Equal(expected, received);
        conn.Close();
    }

    [Fact]
    public void ClosingFlushesWhatWasAlreadySent()
    {
        using var listener = Listen();
        var conn = new FramedConn();
        conn.Connect(IPAddress.Loopback.ToString(), PortOf(listener));
        using var server = listener.AcceptTcpClient();
        WaitFor(() => conn.Connected);

        var packet = new Packet(GameOpcodes.GS_LOGOUT);
        packet.WriteByte(0);
        conn.Send(packet);
        conn.Close();

        Assert.False(conn.Connected);
        var expected = FramedConn.Frame(packet.GetBytes());
        var received = new byte[expected.Length];
        server.GetStream().ReadExactly(received);
        Assert.Equal(expected, received);
    }

    [Fact]
    public void ClosingWithFlushDeliversTheLastPacketBeforeReturning()
    {
        using var listener = Listen();
        var conn = new FramedConn();
        conn.Connect(IPAddress.Loopback.ToString(), PortOf(listener));
        using var server = listener.AcceptTcpClient();
        WaitFor(() => conn.Connected);

        var packet = new Packet(GameOpcodes.GS_LOGOUT);
        packet.WriteByte(0);
        conn.Send(packet);
        conn.CloseAndFlush();

        var expected = FramedConn.Frame(packet.GetBytes());
        var received = new byte[expected.Length];
        server.GetStream().ReadExactly(received);
        Assert.Equal(expected, received);
        Assert.Equal(0, server.GetStream().Read(new byte[1]));
    }

    [Fact]
    public void TheOldConnectionDyingDoesNotDropTheNewOne()
    {
        using var first = Listen();
        using var second = Listen();
        var conn = new FramedConn();
        conn.Connect(IPAddress.Loopback.ToString(), PortOf(first));
        var oldServer = first.AcceptTcpClient();
        WaitFor(() => conn.Connected);

        conn.Connect(IPAddress.Loopback.ToString(), PortOf(second));
        using var newServer = second.AcceptTcpClient();
        WaitFor(() => conn.Connected);
        oldServer.GetStream().Write(FramedConn.Frame([7]));
        oldServer.Dispose();
        Thread.Sleep(Settle);

        Assert.True(conn.Connected);
        Assert.Null(conn.LastError);
        Assert.False(conn.TryReceive(out _));
        conn.Close();
    }

    [Fact]
    public void ANewLoginConnectionNeverInheritsTheOldSessionSeed()
    {
        byte[] oldSeed = [1, 2];
        byte[] newSeed = [3, 4, 5];
        byte[] plain = [(byte)LoginOpcodes.LS_SERVERLIST, 6, 7];
        using var first = Listen();
        using var second = Listen();
        var conn = new LoginConn();
        conn.Connect(IPAddress.Loopback.ToString(), PortOf(first));
        var oldServer = first.AcceptTcpClient();
        oldServer.GetStream().Write(FramedConn.Frame(Cryption(oldSeed)));
        WaitFor(() => conn.CryptoReady);

        conn.Connect(IPAddress.Loopback.ToString(), PortOf(second));
        Assert.False(conn.CryptoReady);
        using var newServer = second.AcceptTcpClient();
        oldServer.GetStream().Write(FramedConn.Frame(Cryption(oldSeed)));
        oldServer.Dispose();
        WaitFor(() => conn.Connected);
        Thread.Sleep(Settle);
        Assert.False(conn.CryptoReady);

        var hello = new Packet(LoginOpcodes.LS_VERSION_REQ);
        conn.Send(hello);
        var expected = FramedConn.Frame(hello.GetBytes());
        var sent = new byte[expected.Length];
        newServer.GetStream().ReadExactly(sent);
        Assert.Equal(expected, sent);

        newServer.GetStream().Write(FramedConn.Frame(Cryption(newSeed)));
        newServer.GetStream().Write(FramedConn.Frame(LoginSeedCipher.Protect(plain, newSeed)));
        Packet? handshake = null;
        WaitFor(() => conn.TryReceive(out handshake));
        Packet? packet = null;
        WaitFor(() => conn.TryReceive(out packet));

        Assert.Equal((byte)LoginOpcodes.LS_CRYPTION, handshake!.GetOpcode());
        Assert.Equal(plain, packet!.GetBytes());
        conn.Close();
    }

    private static byte[] Cryption(byte[] seed) => [(byte)LoginOpcodes.LS_CRYPTION, (byte)seed.Length, .. seed];

    [Fact]
    public void ARefusedConnectionReportsFailure()
    {
        var listener = Listen();
        int port = PortOf(listener);
        listener.Stop();
        var conn = new FramedConn();
        conn.Connect(IPAddress.Loopback.ToString(), port);

        WaitFor(() => conn.ConnectFailed);
        Assert.False(conn.Connected);
        Assert.NotNull(conn.LastError);
    }

    [Fact]
    public void SendingWhileDisconnectedIsIgnored()
    {
        var conn = new FramedConn();
        conn.Send(new Packet(GameOpcodes.GS_PING));
        Assert.False(conn.Connected);
        Assert.False(conn.TryReceive(out _));
    }
}
