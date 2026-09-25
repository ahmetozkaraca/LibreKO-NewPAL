using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace LibreKO.Game.Tests;

internal sealed class InterestWorld
{
    public const byte Zone = 21;
    public const short FullHp = 100;
    public const byte Moving = 3;
    public static readonly TimeSpan BroadcastTick = TimeSpan.FromMilliseconds(100);

    private readonly Dictionary<int, List<Packet>> _received = [];

    public InterestWorld(Action<InterestSettings>? configure = null)
    {
        var settings = new GameServerSettings();
        configure?.Invoke(settings.Interest);
        Policy = new InterestPolicy(Options.Create(settings), Clock);
        Fanout = new MovementFanout(Sessions, Policy);
        Events = new WorldEventFanout(Sessions, Policy);
    }

    public WorldEventFanout Events { get; }

    public static void Show(UserSession viewer, params UserSession[] users) =>
        viewer.Interest.Visible.Reconcile(_ => users, long.MaxValue, _ => { });

    public static void Congest(UserSession session, int queuedPackets) =>
        session.Client.QueuedPackets.Returns(queuedPackets);

    public ManualClock Clock { get; } = new();

    public SessionManager Sessions { get; } = new();

    public InterestPolicy Policy { get; }

    public MovementFanout Fanout { get; }

    public UserSession Join(int characterId, float x, float z)
    {
        var session = Enter(characterId, x, z);
        if (!Policy.TracksVisibility || Policy.CapFor(session) != InterestPolicy.Unlimited)
            return session;

        foreach (var other in Sessions.Snapshot())
        {
            if (ReferenceEquals(other, session))
                continue;

            other.Interest.Visible.Admit(session, always: true, InterestPolicy.Unlimited, () => { });
            session.Interest.Visible.Admit(other, always: true, InterestPolicy.Unlimited, () => { });
        }

        return session;
    }

    private UserSession Enter(int characterId, float x, float z)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var packets = new List<Packet>();
        client.SendPacket(Arg.Do<Packet>(packets.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _received[characterId] = packets;

        var session = Sessions.CreateSession(client, characterId, characterId);
        session.ZoneId = Zone;
        session.X = x;
        session.Z = z;
        session.Hp = FullHp;
        Sessions.Regions.AddToRegion(session);
        return session;
    }

    public NpcInstance Spawn(float x, float z) => Sessions.Regions.SpawnNpc(new NpcInstance
    {
        IsMonster = true,
        ZoneId = Zone,
        X = x,
        Z = z,
        SpawnX = x,
        SpawnZ = z,
        Hp = FullHp,
        MaxHp = FullHp,
    });

    public List<Packet> Received(UserSession session) => _received[session.CharacterId];

    public void Forget(UserSession session) => _received[session.CharacterId].Clear();

    public static void Move(UserSession mover, float x, byte echo = Moving)
    {
        mover.X = x;
        mover.MoveOldWillX = (ushort)(x * 10);
        mover.MoveOldWillZ = (ushort)(mover.Z * 10);
        mover.MoveOldSpeed = echo == WorldMovementService.MoveEchoFinish ? (short)0 : (short)45;
        mover.MoveOldEcho = echo;
        mover.Interest.Publish(new PublishedMove(
            new MoveBatchPacketWriter.PlayerMove(
                mover.CharacterId, mover.MoveOldWillX, mover.MoveOldWillZ, mover.MoveOldWillY, mover.MoveOldSpeed, echo),
            settled: false));
    }

    public void Tick()
    {
        Clock.Advance(BroadcastTick);
        Fanout.FlushPlayers();
    }

    public List<(ushort X, byte Echo)> PlayerMovesOf(UserSession viewer, UserSession mover)
    {
        var moves = new List<(ushort X, byte Echo)>();
        foreach (var packet in Received(viewer))
        {
            packet.ResetOffset();
            if (packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE)
                ReadPlayerMove(packet, mover.CharacterId, moves);
            else if (packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE_BATCH)
            {
                var count = packet.ReadShort();
                for (var i = 0; i < count; i++)
                    ReadPlayerMove(packet, mover.CharacterId, moves);
            }
        }

        return moves;
    }

    public List<short> NpcMovesOf(UserSession viewer, NpcInstance npc)
    {
        var moves = new List<short>();
        foreach (var packet in Received(viewer))
        {
            packet.ResetOffset();
            if (packet.GetOpcode() == (byte)GameOpcodes.GS_NPC_MOVE)
                ReadNpcMove(packet, npc.UniqueId, moves);
            else if (packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE_BATCH)
            {
                var players = packet.ReadShort();
                for (var i = 0; i < players; i++)
                    ReadPlayerMove(packet, npc.UniqueId, []);
                var npcs = packet.ReadShort();
                for (var i = 0; i < npcs; i++)
                    ReadNpcMove(packet, npc.UniqueId, moves);
            }
        }

        return moves;
    }

    private static void ReadPlayerMove(Packet packet, int characterId, List<(ushort X, byte Echo)> moves)
    {
        var id = packet.ReadInt();
        var x = packet.ReadUShort();
        _ = packet.ReadUShort();
        _ = packet.ReadUShort();
        _ = packet.ReadShort();
        var echo = packet.ReadByte();
        if (id == characterId)
            moves.Add((x, echo));
    }

    private static void ReadNpcMove(Packet packet, int uniqueId, List<short> moves)
    {
        _ = packet.ReadByte();
        var id = packet.ReadInt();
        var x = packet.ReadShort();
        _ = packet.ReadShort();
        _ = packet.ReadShort();
        _ = packet.ReadUShort();
        if (id == uniqueId)
            moves.Add(x);
    }
}
