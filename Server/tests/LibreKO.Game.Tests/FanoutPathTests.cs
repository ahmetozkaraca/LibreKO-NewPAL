using System.Net;
using System.Net.Sockets;
using System.Numerics;
using FluentAssertions;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class FanoutPathTests : GameTestBase
{
    private const byte Zone = 21;
    private const float X = 100f;
    private const float Z = 100f;
    private const int Skill = 107705;
    private const int OtherSkill = 107710;
    private const int Caster = 1;
    private const int Target = 2;
    private const byte MoveEchoMove = 3;
    private const float PositionScale = 10f;
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan PruneAge = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PastRelationMemory = TimeSpan.FromSeconds(10);
    private const int MassAttackers = 40;
    private const int FirstAttacker = 100;
    private const int SkillsFillingEverySlot = 64;
    private const int OtherCaster = 3;
    private const int SharedSkill = 5;

    [Fact]
    public void AMoveStateClaimsEachVersionOnceAndDefersWhatIsNotDue()
    {
        var state = new MoveFanoutState<MoveBatchPacketWriter.NpcMove>();
        var interval = TimeSpan.FromSeconds(1).Ticks;
        long now = interval;
        state.Publish(new MoveBatchPacketWriter.NpcMove(10_001, 1, 0, 0, 20));

        state.Claim(Target, interval, now).Should().Be(MoveClaim.Due);
        state.Claim(Target, interval, now).Should().Be(MoveClaim.Current);

        state.Publish(new MoveBatchPacketWriter.NpcMove(10_001, 2, 0, 0, 20));
        state.Claim(Target, interval, now + Tick.Ticks).Should().Be(MoveClaim.NotDue);
        state.Claim(Target, InterestPolicy.EveryUpdate, now + Tick.Ticks).Should().Be(MoveClaim.Due);
    }

    [Fact]
    public void AMoveStateForgetsViewersItHasNotServedForAWhile()
    {
        var state = new MoveFanoutState<MoveBatchPacketWriter.NpcMove>();
        state.Publish(new MoveBatchPacketWriter.NpcMove(10_001, 1, 0, 0, 20));
        state.Claim(Target, InterestPolicy.EveryUpdate, 0).Should().Be(MoveClaim.Due);

        state.Prune(PruneAge.Ticks * 3, PruneAge.Ticks);

        state.Claim(Target, InterestPolicy.EveryUpdate, PruneAge.Ticks * 3).Should().Be(MoveClaim.Due,
            "a forgotten viewer is treated as new and gets the current position again");
    }

    [Fact]
    public void AnEffectOutboxBatchesWhatItHoldsAndDropsACastingCancelledInTheSameTick()
    {
        var outbox = new EffectOutbox();
        var client = new CountingClient();
        var casting = EffectRecord.Magic(MagicProcessOpcode.Casting, Skill, Caster, Caster, []);
        var fail = EffectRecord.Magic(MagicProcessOpcode.Fail, Skill, Caster, Caster, []);
        var other = EffectRecord.Magic(MagicProcessOpcode.Effecting, OtherSkill, Caster, Target, []);

        outbox.Add(casting, EventTier.Near);
        outbox.Holds(fail).Should().BeTrue("the fail must wait behind its casting");
        outbox.Add(fail, EventTier.Near);
        outbox.Add(other, EventTier.Near);
        outbox.Flush(Unlimited(), client);

        client.Sent.Should().ContainSingle().Which.Should().Be((GameOpcodes.GS_EFFECT_BATCH, 1));
        outbox.Holds(fail).Should().BeFalse();
    }

    [Fact]
    public void AnEffectOutboxOnlyLetsAnAbortThroughForACastingTheViewerSaw()
    {
        var outbox = new EffectOutbox();
        var casting = EffectRecord.Magic(MagicProcessOpcode.Casting, Skill, Caster, Caster, []);
        var fail = EffectRecord.Magic(MagicProcessOpcode.Fail, Skill, Caster, Caster, []);

        outbox.AdmitImmediate(fail).Should().BeFalse();
        outbox.AdmitImmediate(casting).Should().BeTrue();
        outbox.Closes(fail).Should().BeTrue();

        outbox.Forget(Caster);

        outbox.Closes(fail).Should().BeFalse("a caster that left the set has no open casting any more");
        outbox.AdmitImmediate(fail).Should().BeFalse();
    }

    [Fact]
    public void AnEffectOutboxWithABudgetKeepsTheViewersOwnEventsAndDropsFarOnes()
    {
        var outbox = new EffectOutbox();
        var client = new CountingClient();
        var own = EffectRecord.Attack(AttackResult.Succeeded, Caster, Target);
        var far = EffectRecord.Magic(MagicProcessOpcode.Effecting, OtherSkill, Caster, Caster, [1, 2, 3, 4, 5, 6, 7]);
        var budget = new EffectBudget(0, TimeSpan.TicksPerSecond, EffectBatchPacketWriter.SizeOf(own), Congested: false);

        outbox.Add(own, EventTier.Self);
        outbox.Add(far, EventTier.Far);
        outbox.Flush(budget, client);

        client.Sent.Should().ContainSingle().Which.Should().Be((GameOpcodes.GS_EFFECT_BATCH, 1));
    }

    [Fact]
    public void AVictimOfAMassFightRemembersEveryRecentAttackerAndForgetsOnlyStaleOnes()
    {
        var world = new InterestWorld(interest => interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap);
        var victim = world.Join(Target, X, Z);
        var attackers = Enumerable.Range(FirstAttacker, MassAttackers).Select(id => world.Join(id, X + 1, Z)).ToList();

        foreach (var attacker in attackers)
            world.Policy.NoteAttack(attacker, victim);

        attackers.Should().OnlyContain(attacker => world.Policy.AlwaysShows(victim, attacker, world.Policy.Now),
            "every attacker still inside the relation memory keeps its place in the victim's set");

        world.Clock.Advance(PastRelationMemory);
        var late = world.Join(FirstAttacker + MassAttackers, X + 1, Z);
        world.Policy.NoteAttack(late, victim);

        world.Policy.AlwaysShows(victim, late, world.Policy.Now).Should().BeTrue();
        world.Policy.AlwaysShows(victim, attackers[0], world.Policy.Now).Should().BeFalse();
    }

    [Fact]
    public void ARemovedViewerIsNeverAdmittedOrReconciledBackAsAnObserver()
    {
        var world = new InterestWorld(interest => interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap);
        var viewer = world.Join(1, X, Z);
        var user = world.Join(2, X + 1, Z);

        world.Sessions.RemoveSession(viewer);
        var admitted = viewer.Interest.Visible.Admit(user, always: true, InterestPolicy.Unlimited, () => { });
        InterestWorld.Show(viewer, user);

        admitted.Should().BeFalse();
        Observers(user).Should().BeEmpty("a closed session must not be kept alive as somebody's viewer");
    }

    [Fact]
    public void AReturningCharacterObservesAlongsideItsOldSessionUntilThatOneLeaves()
    {
        var world = new InterestWorld(interest => interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap);
        var user = world.Join(2, X + 1, Z);
        var old = new UserSession(Substitute.For<IClient>(), 1, 1);
        var returning = new UserSession(Substitute.For<IClient>(), 1, 1);

        user.Interest.Observers.Add(old);
        user.Interest.Observers.Add(returning);
        user.Interest.Observers.Remove(old);

        Observers(user).Should().ContainSingle().Which.Should().BeSameAs(returning);
    }

    [Fact]
    public void APendingCastingIsMatchedByItsExactCasterAndSkill()
    {
        var outbox = new EffectOutbox();
        for (var skill = 0; skill < SkillsFillingEverySlot; skill++)
            outbox.Add(EffectRecord.Magic(MagicProcessOpcode.Casting, skill, Caster, Caster, []), EventTier.Near);

        outbox.Holds(EffectRecord.Magic(MagicProcessOpcode.Fail, SharedSkill, Caster, Caster, [])).Should().BeTrue();
        outbox.Holds(EffectRecord.Magic(MagicProcessOpcode.Fail, SharedSkill, OtherCaster, OtherCaster, []))
            .Should().BeFalse("another caster's fail never waits behind a casting it did not start");
        outbox.AdmitImmediate(EffectRecord.Magic(MagicProcessOpcode.Fail, SharedSkill, OtherCaster, OtherCaster, []))
            .Should().BeFalse();
    }

    [Fact]
    public void SettlingAMoveSettlesTheNewestPublishedOneOrTheCurrentPosition()
    {
        var world = new InterestWorld();
        var mover = world.Join(1, X, Z);
        var fallback = new MoveBatchPacketWriter.PlayerMove(mover.CharacterId, 1, 2, 3, 0, MoveEchoMove);

        mover.Interest.SettleMove(fallback);
        mover.Interest.Published!.Should().Match<PublishedMove>(move => move.Settled && move.Move == fallback);

        InterestWorld.Move(mover, X + 1);
        var newest = mover.Interest.Published!;
        mover.Interest.SettleMove(fallback);

        mover.Interest.Published!.Settled.Should().BeTrue();
        mover.Interest.Published!.Move.Should().Be(newest.Move, "a move committed before the settle is the one that gets settled");
    }

    [Fact]
    public void AViewerLeavesTheObserversOfEveryoneItStopsShowing()
    {
        var world = new InterestWorld(interest => interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap);
        var viewer = world.Join(1, X, Z);
        var shown = world.Join(2, X + 1, Z);
        var dropped = world.Join(3, X + 2, Z);
        InterestWorld.Show(viewer, shown, dropped);

        Observers(dropped).Should().Equal(viewer);
        InterestWorld.Show(viewer, shown);

        Observers(shown).Should().Equal(viewer);
        Observers(dropped).Should().BeEmpty();

        world.Sessions.RemoveSession(viewer);
        Observers(shown).Should().BeEmpty("a player who logs out is nobody's viewer any more");
    }

    [Fact]
    public void AnEventReachesTheSubjectsObserversAndPartyButNotTheRestOfTheRegion()
    {
        var world = new InterestWorld(interest => interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap);
        var caster = world.Join(Caster, X, Z);
        var observer = world.Join(10, X + 1, Z);
        var member = world.Join(11, X + 2, Z);
        var stranger = world.Join(12, X + 3, Z);
        InterestWorld.Show(observer, caster);
        var party = world.Sessions.Parties.CreateParty((short)caster.CharacterId);
        party.TryAddMember((short)member.CharacterId);
        caster.PartyIndex = party.Index;
        member.PartyIndex = party.Index;

        world.Events.Magic(caster, MagicProcessOpcode.Effecting, Skill, caster.CharacterId, caster.CharacterId);

        world.Received(observer).Should().ContainSingle();
        world.Received(member).Should().ContainSingle();
        world.Received(stranger).Should().BeEmpty();
    }

    [Fact]
    public async Task AnAcceptedMoveIsPublishedWholeSoALaterMoveCannotTearIt()
    {
        var clock = new ManualClock();
        using var provider = CreateProvider(_ => { }, configureServices: services => services.AddSingleton<TimeProvider>(clock));
        var sessions = provider.GetRequiredService<SessionManager>();
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var mover = sessions.CreateSession(client, Caster, Caster);
        mover.ZoneId = Zone;
        mover.X = X;
        mover.Z = Z;
        mover.MaxHp = InterestWorld.FullHp;
        mover.Hp = InterestWorld.FullHp;
        sessions.Regions.AddToRegion(mover);
        clock.Advance(Tick);

        await provider.GetRequiredService<IWorldMovementService>().HandleMoveAsync(client, MovePacket(X + 1, Z));
        var published = mover.Interest.Published;
        mover.MoveOldWillX = 0;
        mover.MoveOldWillZ = 0;
        mover.MoveOldEcho = 0;

        published.Should().NotBeNull();
        published!.Settled.Should().BeFalse();
        published.Move.Should().Be(new MoveBatchPacketWriter.PlayerMove(
            Caster, (ushort)((X + 1) * PositionScale), (ushort)(Z * PositionScale), 0, 0, MoveEchoMove));
        mover.Interest.Published.Should().BeSameAs(published, "the tick reads only the published move, never the live fields");
    }

    private static List<UserSession> Observers(UserSession user)
    {
        var observers = new List<UserSession>();
        user.Interest.Observers.CopyTo(observers);
        return observers;
    }

    private static EffectBudget Unlimited() =>
        new(0, TimeSpan.TicksPerSecond, InterestSettings.NoByteBudget, Congested: false);

    private static Packet MovePacket(float x, float z)
    {
        var wireX = (ushort)MathF.Round(x * PositionScale);
        var wireZ = (ushort)MathF.Round(z * PositionScale);
        var packet = new Packet(GameOpcodes.GS_MOVE);
        packet.WriteUShort(wireX);
        packet.WriteUShort(wireZ);
        packet.WriteUShort(0);
        packet.WriteShort(0);
        packet.WriteByte(MoveEchoMove);
        packet.WriteUShort(wireX);
        packet.WriteUShort(wireZ);
        packet.WriteUShort(0);
        packet.ResetOffset();
        return packet;
    }
}

[CollectionDefinition(nameof(CrowdAllocationTests), DisableParallelization = true)]
public sealed class CrowdAllocationCollection;

[Collection(nameof(CrowdAllocationTests))]
public class CrowdAllocationTests
{
    private const byte Zone = 21;
    private const float X = 100f;
    private const float Z = 100f;
    private const int Crowd = 200;
    private const int WarmUpTicks = 40;
    private const int Windows = 5;
    private const int TicksPerWindow = 5;
    private const long AllocationPerViewerTick = 2048;
    private const byte MoveEchoMove = 3;
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void ACappedCrowdTickAllocatesOnlyTheBatchPacketsItSends()
    {
        var settings = new GameServerSettings();
        settings.Interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap;
        settings.Interest.TieredMovement = true;
        settings.Interest.BatchMovement = true;
        var clock = new ManualClock();
        var policy = new InterestPolicy(Options.Create(settings), clock);
        var sessions = new SessionManager();
        var fanout = new MovementFanout(sessions, policy);
        var crowd = new UserSession[Crowd];
        for (var id = 0; id < Crowd; id++)
        {
            var session = sessions.CreateSession(new CountingClient(WarmUpTicks + Windows * TicksPerWindow), id + 1, id + 1);
            session.ZoneId = Zone;
            session.X = X + id % 10;
            session.Z = Z + id / 10;
            session.Hp = InterestWorld.FullHp;
            session.Interest.AcceptsMoveBatch = true;
            sessions.Regions.AddToRegion(session);
            crowd[id] = session;
        }

        foreach (var viewer in crowd)
            viewer.Interest.Visible.Reconcile(_ => crowd.Where(user => user != viewer).ToList(), long.MaxValue, _ => { });

        var tick = 0;
        for (; tick < WarmUpTicks; tick++)
            MoveEveryone(crowd, clock, fanout, tick);

        var quietest = long.MaxValue;
        for (var window = 0; window < Windows; window++)
        {
            var before = GC.GetTotalAllocatedBytes(precise: true);
            for (var step = 0; step < TicksPerWindow; step++, tick++)
                MoveEveryone(crowd, clock, fanout, tick);
            quietest = Math.Min(quietest, GC.GetTotalAllocatedBytes(precise: true) - before);
        }

        quietest.Should().BeLessThan((long)Crowd * TicksPerWindow * AllocationPerViewerTick,
            "each viewer tick may allocate its batch packet and each mover its published move, nothing per pair");
        crowd.Select(user => ((CountingClient)user.Client).Sent.Count).Should().OnlyContain(count => count == tick);
    }

    private static void MoveEveryone(UserSession[] crowd, ManualClock clock, MovementFanout fanout, int tick)
    {
        foreach (var mover in crowd)
            mover.Interest.Publish(new PublishedMove(
                new MoveBatchPacketWriter.PlayerMove(mover.CharacterId, (ushort)tick, 0, 0, 0, MoveEchoMove), settled: false));
        clock.Advance(Tick);
        fanout.FlushPlayers();
    }
}

internal sealed class CountingClient(int expectedPackets = 0) : IClient
{
    public List<(GameOpcodes Opcode, int Records)> Sent { get; } = new(expectedPackets);
    public Guid Id { get; } = Guid.NewGuid();
    public Socket Socket => throw new NotSupportedException();
    public IPAddress? RemoteAddress => IPAddress.Loopback;
    public uint PacketSequenceId { get; set; }
    public uint SendSequenceId { get; set; }
    public int AccountId { get; set; }
    public int CharacterId { get; set; }
    public bool ExpectedClose { get; set; }
    public bool IsCryptoEnabled => false;
    public bool IsConnected => true;
    public int QueuedPackets => 0;

    public void EnableCrypto(BigInteger publicKey)
    {
    }

    public void EnableLoginCrypto(byte[] seedBytes)
    {
    }

    public Task SendPacket(Packet packet, CancellationToken ct = default)
    {
        var records = packet.GetLength() >= sizeof(ushort) ? BitConverter.ToUInt16(packet.Payload) : 0;
        lock (Sent)
            Sent.Add(((GameOpcodes)packet.GetOpcode(), records));
        packet.Recycle();
        return Task.CompletedTask;
    }

    public Task<Packet> ReceivePacket(CancellationToken ct = default) => throw new NotSupportedException();

    public string? ExpiredDeadline() => null;

    public void Disconnect()
    {
    }

    public PacketCipher? GetPacketCipher() => null;
}
