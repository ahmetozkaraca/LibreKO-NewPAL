using System.Buffers;
using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class PacketInboxTests
{
    private const int Self = 1;
    private const int Monster = 10_001;
    private const int OtherMonster = 10_002;
    private const long Budget = 10;
    private const long MaxDeferral = 100;
    private const long HandleCost = 4;
    private const byte InOutIn = 1;
    private const byte InOutOut = 2;

    private sealed class Game
    {
        public long Now;
        public long ApplyCost;
        public readonly List<string> Log = new();
        public readonly PacketInbox Inbox;

        public Game() => Inbox = new PacketInbox(Handle, Apply, () => Now, Budget, MaxDeferral);

        private void Handle(Packet p)
        {
            Now += HandleCost;
            var op = (GameOpcodes)p.GetOpcode();
            switch (op)
            {
                case GameOpcodes.GS_MOVE:
                    int id = p.ReadInt();
                    Inbox.Move(id, new EntityMove(p.ReadUShort(), 0f, 0f, 0f, true));
                    break;
                case GameOpcodes.GS_NPC_INOUT:
                    byte type = p.ReadByte();
                    int subject = p.ReadInt();
                    Inbox.Flush(subject);
                    Log.Add($"{(type == InOutOut ? "out" : "in")} {subject}");
                    break;
                case GameOpcodes.GS_DEAD:
                    int victim = p.ReadInt();
                    Inbox.Flush(victim);
                    Log.Add($"dead {victim}");
                    break;
                default:
                    Log.Add(op.ToString());
                    break;
            }
        }

        private void Apply(int id, EntityMove move)
        {
            Now += ApplyCost;
            Log.Add($"move {id} {move.X}");
        }

        public void Receive(Packet packet) => Inbox.Enqueue(packet, Self);

        public void Frame() => Inbox.Drain();
    }

    private static Packet Move(int id, ushort x)
    {
        var p = new Packet(GameOpcodes.GS_MOVE);
        p.WriteInt(id);
        p.WriteUShort(x);
        return p;
    }

    private static Packet NpcInOut(byte type, int id)
    {
        var p = new Packet(GameOpcodes.GS_NPC_INOUT);
        p.WriteByte(type);
        p.WriteInt(id);
        return p;
    }

    private static Packet Dead(int id)
    {
        var p = new Packet(GameOpcodes.GS_DEAD);
        p.WriteInt(id);
        return p;
    }

    private static Packet Bare(GameOpcodes op) => new(op);

    private static Packet Pooled(Packet source)
    {
        var bytes = source.GetBytes();
        var rented = ArrayPool<byte>.Shared.Rent(bytes.Length);
        bytes.CopyTo(rented, 0);
        return Packet.WrapPooled(rented, bytes.Length);
    }

    [Fact]
    public void SupersededMovesCollapseIntoTheNewestOne()
    {
        var game = new Game();
        game.Receive(Move(Monster, 1));
        game.Receive(Move(Monster, 2));
        game.Receive(Move(Monster, 3));
        game.Frame();

        Assert.Equal([$"move {Monster} 3"], game.Log);
    }

    [Fact]
    public void AMoveIsAppliedBeforeTheOutThatFollowsIt()
    {
        var game = new Game();
        game.Receive(Move(Monster, 1));
        game.Receive(NpcInOut(InOutOut, Monster));
        game.Frame();

        Assert.Equal([$"move {Monster} 1", $"out {Monster}"], game.Log);
    }

    [Fact]
    public void MovesOnEitherSideOfAnOutAndSpawnAreNotMerged()
    {
        var game = new Game();
        game.Receive(NpcInOut(InOutIn, Monster));
        game.Receive(Move(Monster, 1));
        game.Receive(NpcInOut(InOutOut, Monster));
        game.Receive(NpcInOut(InOutIn, Monster));
        game.Receive(Move(Monster, 2));
        game.Frame();
        game.Frame();

        Assert.Equal(
            [$"in {Monster}", $"move {Monster} 1", $"out {Monster}", $"in {Monster}", $"move {Monster} 2"],
            game.Log);
    }

    [Fact]
    public void AStateChangeKeepsTheMovesAroundIt()
    {
        var game = new Game();
        game.Receive(Move(Monster, 1));
        game.Receive(Dead(Monster));
        game.Receive(Move(Monster, 2));
        game.Frame();

        Assert.Equal([$"move {Monster} 1", $"dead {Monster}", $"move {Monster} 2"], game.Log);
    }

    [Fact]
    public void AnotherEntitysEventDoesNotStopCoalescing()
    {
        var game = new Game();
        game.Receive(Move(Monster, 1));
        game.Receive(Dead(OtherMonster));
        game.Receive(Move(Monster, 2));
        game.Frame();

        Assert.Equal([$"dead {OtherMonster}", $"move {Monster} 2"], game.Log);
    }

    [Fact]
    public void APacketThatDoesNotOrderItsMovesFlushesThemFirst()
    {
        var game = new Game();
        game.Receive(Move(Monster, 1));
        game.Receive(Bare(GameOpcodes.GS_CORPSE));
        game.Receive(Move(Monster, 2));
        game.Frame();

        Assert.Equal([$"move {Monster} 1", nameof(GameOpcodes.GS_CORPSE), $"move {Monster} 2"], game.Log);
    }

    [Fact]
    public void OwnVitalsAreHandledBeforeWorldTraffic()
    {
        var game = new Game();
        game.Receive(NpcInOut(InOutIn, Monster));
        game.Receive(Bare(GameOpcodes.GS_HP_CHANGE));
        game.Frame();

        Assert.Equal([nameof(GameOpcodes.GS_HP_CHANGE), $"in {Monster}"], game.Log);
    }

    [Fact]
    public void OwnDeathIsHandledBeforeWorldTraffic()
    {
        var game = new Game();
        game.Receive(NpcInOut(InOutIn, Monster));
        game.Receive(Dead(Self));
        game.Frame();

        Assert.Equal([$"dead {Self}", $"in {Monster}"], game.Log);
    }

    [Fact]
    public void AZoneChangeKeepsItsPlaceBetweenOldAndNewTraffic()
    {
        var game = new Game();
        for (int i = 0; i < 6; i++) game.Receive(NpcInOut(InOutIn, Monster + i));
        game.Receive(Bare(GameOpcodes.GS_ZONE_CHANGE));
        game.Receive(Bare(GameOpcodes.GS_HP_CHANGE));
        game.Frame();

        Assert.Equal(nameof(GameOpcodes.GS_ZONE_CHANGE), game.Log[6]);
        Assert.Equal(nameof(GameOpcodes.GS_HP_CHANGE), game.Log[7]);
    }

    private static int Spawned(Game game) => game.Log.Count(line => line.StartsWith("in "));

    [Fact]
    public void ABurstIsSpreadOverFramesButNeverStarves()
    {
        var game = new Game();
        for (int i = 0; i < 60; i++) game.Receive(NpcInOut(InOutIn, Monster + i));

        game.Frame();
        Assert.True(Spawned(game) < 60);

        int frames = 1;
        while (Spawned(game) < 60)
        {
            game.Now += Budget;
            game.Receive(Bare(GameOpcodes.GS_HP_CHANGE));
            int before = game.Log.Count;
            long frameStart = game.Now;
            game.Frame();
            Assert.Equal(nameof(GameOpcodes.GS_HP_CHANGE), game.Log[before]);
            Assert.True(game.Now - frameStart <= FrameBudget.MaxCatchUp * Budget + 2 * HandleCost);
            frames++;
        }

        Assert.True(frames > 1);
    }

    [Fact]
    public void AMoveUnorderedPacketWaitsForEarlierMovesWithoutOverrunningTheFrame()
    {
        var game = new Game { ApplyCost = HandleCost };
        for (int i = 0; i < 40; i++) game.Inbox.Move(Monster + i, new EntityMove(i, 0f, 0f, 0f, true));
        game.Receive(Bare(GameOpcodes.GS_CORPSE));

        long frameStart = game.Now;
        game.Frame();
        Assert.DoesNotContain(nameof(GameOpcodes.GS_CORPSE), game.Log);
        Assert.True(game.Now - frameStart <= FrameBudget.MaxCatchUp * Budget + HandleCost);

        while (!game.Log.Contains(nameof(GameOpcodes.GS_CORPSE)))
        {
            game.Now += Budget;
            frameStart = game.Now;
            game.Frame();
            Assert.True(game.Now - frameStart <= FrameBudget.MaxCatchUp * Budget + 2 * HandleCost);
        }

        Assert.Equal(41, game.Log.Count);
        Assert.Equal(nameof(GameOpcodes.GS_CORPSE), game.Log[^1]);
    }

    [Fact]
    public void DeferredPooledPacketsKeepTheirDataAndAreReleasedOnceHandled()
    {
        var game = new Game();
        var packets = Enumerable.Range(0, 8).Select(i => Pooled(NpcInOut(InOutIn, Monster + i))).ToList();
        foreach (var packet in packets) game.Receive(packet);

        game.Frame();
        int firstFrame = game.Log.Count;
        Assert.True(firstFrame < packets.Count);
        Assert.All(packets.Skip(firstFrame), p => Assert.True(p.GetLength() > 0));

        game.Now += MaxDeferral;
        while (game.Log.Count < packets.Count) game.Frame();

        Assert.Equal(Enumerable.Range(0, 8).Select(i => $"in {Monster + i}"), game.Log);
        Assert.All(packets, p => Assert.Equal(0, p.GetLength()));
    }

    [Fact]
    public void ClearReleasesPendingPacketsAndForgetsPendingMoves()
    {
        var game = new Game();
        var pending = Pooled(NpcInOut(InOutIn, Monster));
        game.Inbox.Move(Monster, new EntityMove(1f, 0f, 0f, 0f, true));
        game.Receive(pending);

        game.Inbox.Clear();
        game.Frame();

        Assert.Empty(game.Log);
        Assert.Equal(0, pending.GetLength());
    }
}
