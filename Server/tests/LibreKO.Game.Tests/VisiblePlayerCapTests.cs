using FluentAssertions;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class VisiblePlayerCapTests : GameTestBase
{
    private const int Cap = 2;
    private const float Hysteresis = 1.5f;
    private const byte Zone = 21;
    private const float ViewerX = 100f;
    private const float Z = 100f;

    private static long s_pass;

    private static long NextPass() => Interlocked.Increment(ref s_pass);

    [Fact]
    public void EveryoneIsShownWhileTheCrowdFitsTheCap()
    {
        Chosen([Candidate(1, 50f), Candidate(2, 10f)], []).Should().BeEquivalentTo([1, 2]);
    }

    [Fact]
    public void TheNearestPlayersFillTheCap()
    {
        Chosen([Candidate(1, 40f), Candidate(2, 10f), Candidate(3, 30f), Candidate(4, 20f)], [])
            .Should().BeEquivalentTo([2, 4]);
    }

    [Fact]
    public void TheNearestAreFoundInALargeCrowdWithoutSortingIt()
    {
        var crowd = Enumerable.Range(1, 500).Select(id => Candidate(id, (id * 7919 % 500) + 1f)).ToArray();

        var chosen = new List<int>();
        VisibleSetSelector.Select(crowd, _ => false, 20, Hysteresis, 1f, chosen);

        chosen.Select(index => crowd[index].DistanceSquared).Should().BeEquivalentTo(
            crowd.Select(candidate => candidate.DistanceSquared).Order().Take(20));
    }

    [Fact]
    public void AlwaysShownPlayersAreKeptEvenFarAndBeyondTheCap()
    {
        Chosen([Candidate(1, 40f, always: true), Candidate(2, 10f), Candidate(3, 30f, always: true), Candidate(4, 20f)], [])
            .Should().BeEquivalentTo([1, 3]);
    }

    [Fact]
    public void AShownPlayerIsOnlyDisplacedByAClearlyNearerOne()
    {
        HashSet<int> shown = [1, 2];

        Chosen([Candidate(1, 10f), Candidate(2, 12f), Candidate(3, 11f)], shown)
            .Should().BeEquivalentTo([1, 2], "a small shuffle in distance must not flicker the set");
        Chosen([Candidate(1, 10f), Candidate(2, 12f), Candidate(3, 5f)], shown)
            .Should().BeEquivalentTo([1, 3]);
    }

    [Fact]
    public void AClanMateRanksNearerButIsNoLongerForcedPastTheCap()
    {
        VisibleCandidate[] crowd = [Candidate(1, 10f), Candidate(2, 12f), new(3, 30f * 30f, Always: false, Boosted: true)];

        Chosen(crowd, []).Should().BeEquivalentTo([1, 2]);
        Chosen(crowd, [], boost: 4f).Should().BeEquivalentTo([1, 3]);
    }

    [Fact]
    public async Task AnAnnouncedCapIsHonouredUpToTheServerLimitAndDropsTheFarthestWithOut()
    {
        using var provider = CreateProvider(
            _ => { },
            configureSettings: settings =>
            {
                settings.Interest.VisiblePlayerCap = 3;
                settings.Interest.AnnouncedCapLimit = 3;
            });
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        var nearest = world.Join(2, ViewerX + 5);
        var second = world.Join(3, ViewerX + 10);
        var third = world.Join(4, ViewerX + 20);
        var visibility = provider.GetRequiredService<IWorldVisibilityService>();
        viewer.Interest.AnnouncedCap = 50;
        await visibility.SendRegionUserListAsync(viewer);
        world.RegionListOf(viewer).Should().BeEquivalentTo([nearest.CharacterId, second.CharacterId, third.CharacterId]);
        world.Forget(viewer);

        viewer.Interest.AnnouncedCap = 1;
        visibility.RefreshVisiblePlayers(viewer, NextPass());

        world.InOutOf(viewer).Should().BeEquivalentTo([
            ((byte)InOutType.Out, second.CharacterId),
            ((byte)InOutType.Out, third.CharacterId)]);
        viewer.Interest.Visible.Contains(nearest.CharacterId).Should().BeTrue();
    }

    [Fact]
    public async Task TheRegionListMatchesTheCappedSetAndRanksClanMatesNearer()
    {
        using var provider = CappedProvider(clanBoost: 4f);
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        var nearest = world.Join(2, ViewerX + 5);
        var second = world.Join(3, ViewerX + 10);
        world.Join(4, ViewerX + 20);
        var clanMate = world.Join(5, ViewerX + 30);
        viewer.KnightsId = 9;
        clanMate.KnightsId = 9;

        await provider.GetRequiredService<IWorldVisibilityService>().SendRegionUserListAsync(viewer);

        world.RegionListOf(viewer).Should().BeEquivalentTo([nearest.CharacterId, clanMate.CharacterId]);
        viewer.Interest.Visible.Contains(second.CharacterId).Should().BeFalse();
    }

    [Fact]
    public async Task GeneralChatReachesNearbyPlayersEvenOutsideTheCappedSet()
    {
        using var provider = CappedProvider();
        var world = new Crowd(provider);
        var listener = world.Join(1, ViewerX);
        world.Join(2, ViewerX + 5);
        world.Join(3, ViewerX + 10);
        var speaker = world.Join(4, ViewerX + 20);
        await provider.GetRequiredService<IWorldVisibilityService>().SendRegionUserListAsync(listener);
        listener.Interest.Visible.Contains(speaker.CharacterId).Should().BeFalse();
        world.Forget(listener);

        await provider.GetRequiredService<IChatPacketCoordinator>().HandleAsync(speaker, (byte)ChatType.General, "hello");

        world.Received(listener).Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_CHAT);
    }

    [Fact]
    public async Task AUserSnapshotOnlyAnswersForShownPlayers()
    {
        using var provider = CappedProvider();
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        world.Join(2, ViewerX + 5);
        world.Join(3, ViewerX + 10);
        var hidden = world.Join(4, ViewerX + 20);
        var visibility = provider.GetRequiredService<IWorldVisibilityService>();
        await visibility.SendRegionUserListAsync(viewer);
        world.Forget(viewer);

        var request = new Packet(GameOpcodes.GS_REQ_USERIN);
        request.WriteUShort(3);
        request.WriteInt(2);
        request.WriteInt(3);
        request.WriteInt(hidden.CharacterId);
        request.ResetOffset();
        await visibility.HandleReqUserInAsync(viewer.Client, request);

        var snapshot = world.Received(viewer).Single(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_REQ_USERIN);
        snapshot.ResetOffset();
        snapshot.ReadShort().Should().Be(2);
    }

    [Fact]
    public async Task ARefreshSwapsInTheNewNearestWithOutAndIn()
    {
        using var provider = CappedProvider();
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        world.Join(2, ViewerX + 5);
        var leaving = world.Join(3, ViewerX + 10);
        var arriving = world.Join(4, ViewerX + 40);
        var visibility = provider.GetRequiredService<IWorldVisibilityService>();
        await visibility.SendRegionUserListAsync(viewer);
        world.Forget(viewer);

        leaving.X = ViewerX + 44;
        arriving.X = ViewerX + 2;
        visibility.RefreshVisiblePlayers(viewer, NextPass());

        world.InOutOf(viewer).Should().Equal(
            ((byte)InOutType.Out, leaving.CharacterId),
            ((byte)InOutType.In, arriving.CharacterId));
        viewer.Interest.Visible.Contains(arriving.CharacterId).Should().BeTrue();
        viewer.Interest.Visible.Contains(leaving.CharacterId).Should().BeFalse();
    }

    [Fact]
    public async Task AnArrivalBeyondAFullSetIsHeldBackButAPartyMemberGetsIn()
    {
        using var provider = CappedProvider();
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        world.Join(2, ViewerX + 5);
        world.Join(3, ViewerX + 10);
        var visibility = provider.GetRequiredService<IWorldVisibilityService>();
        await visibility.SendRegionUserListAsync(viewer);
        world.Forget(viewer);

        var stranger = world.Join(4, ViewerX + 1);
        var partner = world.Join(5, ViewerX + 30);
        viewer.PartyIndex = 3;
        partner.PartyIndex = 3;
        await visibility.BroadcastUserInOutAsync(stranger, InOutType.In);
        await visibility.BroadcastUserInOutAsync(partner, InOutType.In);

        world.InOutOf(viewer).Should().Equal(((byte)InOutType.In, partner.CharacterId));
    }

    [Fact]
    public async Task MovesOfAPlayerOutsideTheCappedSetAreNotSent()
    {
        using var provider = CappedProvider();
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        var shown = world.Join(2, ViewerX + 5);
        world.Join(3, ViewerX + 10);
        var hidden = world.Join(4, ViewerX + 20);
        await provider.GetRequiredService<IWorldVisibilityService>().SendRegionUserListAsync(viewer);
        world.Forget(viewer);

        InterestWorld.Move(shown, ViewerX + 6);
        InterestWorld.Move(hidden, ViewerX + 21);
        provider.GetRequiredService<MovementBroadcastService>().FlushMovers();

        world.MoversSeenBy(viewer).Should().Equal(shown.CharacterId);
    }

    [Fact]
    public async Task AWarpSettlesAHeldBackMoveAndOutForgetsThePlayer()
    {
        var clock = new ManualClock();
        using var provider = CreateProvider(
            _ => { },
            configureSettings: settings =>
            {
                settings.Interest.VisiblePlayerCap = Cap;
                settings.Interest.TieredMovement = true;
            },
            configureServices: services => services.AddSingleton<TimeProvider>(clock));
        var world = new Crowd(provider);
        var mover = world.Join(1, 97f);
        var far = world.Join(2, 191f);
        var visibility = provider.GetRequiredService<IWorldVisibilityService>();
        var broadcaster = provider.GetRequiredService<MovementBroadcastService>();
        await visibility.SendRegionUserListAsync(far);

        InterestWorld.Move(mover, 97f);
        broadcaster.FlushMovers();
        clock.Advance(InterestWorld.BroadcastTick);
        InterestWorld.Move(mover, 98f);
        broadcaster.FlushMovers();
        world.Forget(far);

        await visibility.BroadcastUserInOutAsync(mover, InOutType.Warp);
        clock.Advance(TimeSpan.FromSeconds(2));
        broadcaster.FlushMovers();
        world.MoversSeenBy(far).Should().BeEmpty("the move held back for a far viewer is from before the warp");

        await visibility.BroadcastUserInOutAsync(mover, InOutType.Out);
        far.Interest.Visible.Contains(mover.CharacterId).Should().BeFalse();
    }

    [Fact]
    public async Task TheBroadcastTickOnlyRefreshesListedViewersOnceTheyAreDue()
    {
        var clock = new ManualClock();
        using var provider = CreateProvider(
            _ => { },
            configureSettings: settings =>
            {
                settings.Interest.VisiblePlayerCap = Cap;
                settings.Interest.CapRefreshSeconds = 1f;
            },
            configureServices: services => services.AddSingleton<TimeProvider>(clock));
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        world.Join(2, ViewerX + 5);
        var leaving = world.Join(3, ViewerX + 10);
        var arriving = world.Join(4, ViewerX + 40);
        var broadcaster = provider.GetRequiredService<MovementBroadcastService>();

        broadcaster.RefreshVisiblePlayers();
        world.InOutOf(viewer).Should().BeEmpty("a viewer is only refreshed after its first region list");

        await provider.GetRequiredService<IWorldVisibilityService>().SendRegionUserListAsync(viewer);
        leaving.X = ViewerX + 44;
        arriving.X = ViewerX + 2;
        clock.Advance(TimeSpan.FromMilliseconds(500));
        broadcaster.RefreshVisiblePlayers();
        world.InOutOf(viewer).Should().BeEmpty();

        clock.Advance(TimeSpan.FromMilliseconds(1000));
        broadcaster.RefreshVisiblePlayers();
        world.InOutOf(viewer).Should().Equal(
            ((byte)InOutType.Out, leaving.CharacterId),
            ((byte)InOutType.In, arriving.CharacterId));
    }

    [Fact]
    public void APlayerCaughtInTwoRegionsMidCrossingIsShownOnce()
    {
        using var provider = CappedProvider();
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        var nearest = world.Join(2, ViewerX + 5);
        var crossing = world.Join(3, ViewerX + 10);
        crossing.X = ViewerX + 50;
        world.Register(crossing);

        provider.GetRequiredService<IWorldVisibilityService>().RefreshVisiblePlayers(viewer, NextPass());

        world.InOutOf(viewer).Should().BeEquivalentTo([
            ((byte)InOutType.In, nearest.CharacterId),
            ((byte)InOutType.In, crossing.CharacterId)]);
    }

    [Fact]
    public async Task ANearbySnapshotSendsOutForPlayersItDropsFromTheCappedSet()
    {
        using var provider = CappedProvider();
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        var dropped = world.Join(2, ViewerX + 5);
        world.Join(3, ViewerX + 10);
        world.Join(4, ViewerX + 30);
        var visibility = provider.GetRequiredService<IWorldVisibilityService>();
        await visibility.SendRegionUserListAsync(viewer);
        world.Forget(viewer);

        viewer.X = ViewerX + 35;
        await visibility.SendNearbyUsersToClientAsync(viewer);

        world.InOutOf(viewer).Should().Equal(((byte)InOutType.Out, dropped.CharacterId));
        var snapshot = world.Received(viewer).First(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_REQ_USERIN);
        snapshot.ResetOffset();
        snapshot.ReadShort().Should().Be(Cap);
    }

    [Fact]
    public async Task AHiddenAttackerIsShownOnTheNextBroadcastTick()
    {
        var clock = new ManualClock();
        using var provider = CreateProvider(
            _ => { },
            configureSettings: settings =>
            {
                settings.Interest.VisiblePlayerCap = Cap;
                settings.Interest.CapHysteresis = Hysteresis;
            },
            configureServices: services => services.AddSingleton<TimeProvider>(clock));
        var world = new Crowd(provider);
        var victim = world.Join(1, ViewerX);
        world.Join(2, ViewerX + 5);
        world.Join(3, ViewerX + 10);
        var attacker = world.Join(4, ViewerX + 30);
        await provider.GetRequiredService<IWorldVisibilityService>().SendRegionUserListAsync(victim);
        world.Forget(victim);

        await provider.GetRequiredService<ICombatNotificationService>().SendPlayerTargetHpAsync(attacker, victim, damage: 5);
        provider.GetRequiredService<MovementBroadcastService>().RefreshVisiblePlayers();

        world.InOutOf(victim).Should().Contain(((byte)InOutType.In, attacker.CharacterId));
        victim.Interest.Visible.Contains(attacker.CharacterId).Should().BeTrue();
    }

    [Fact]
    public async Task AWarpDropsTheMoveStillPendingFromBeforeIt()
    {
        using var provider = CreateProvider(_ => { });
        var world = new Crowd(provider);
        var viewer = world.Join(1, ViewerX);
        var mover = world.Join(2, ViewerX + 5);
        InterestWorld.Move(mover, ViewerX + 6);

        await provider.GetRequiredService<IWorldVisibilityService>().BroadcastUserInOutAsync(mover, InOutType.Warp);
        provider.GetRequiredService<MovementBroadcastService>().FlushMovers();

        world.MoversSeenBy(viewer).Should().BeEmpty("a move from before the warp would pull the player back");
    }

    private static VisibleCandidate Candidate(int characterId, float distance, bool always = false)
        => new(characterId, distance * distance, always);

    private static List<int> Chosen(VisibleCandidate[] candidates, HashSet<int> shown, float boost = 1f)
    {
        var chosen = new List<int>();
        VisibleSetSelector.Select(candidates, shown.Contains, Cap, Hysteresis, boost, chosen);
        return [.. chosen.Select(index => candidates[index].CharacterId)];
    }

    private static ServiceProvider CappedProvider(float clanBoost = 1f) => CreateProvider(
        _ => { },
        configureSettings: settings =>
        {
            settings.Interest.VisiblePlayerCap = Cap;
            settings.Interest.CapHysteresis = Hysteresis;
            settings.Interest.ClanRankBoost = clanBoost;
        });

    private sealed class Crowd(IServiceProvider provider)
    {
        private readonly SessionManager _sessions = provider.GetRequiredService<SessionManager>();
        private readonly Dictionary<int, List<Packet>> _received = [];

        public UserSession Join(int characterId, float x)
        {
            var client = Substitute.For<IClient>();
            client.Id.Returns(Guid.NewGuid());
            var packets = new List<Packet>();
            client.SendPacket(Arg.Do<Packet>(packets.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
            _received[characterId] = packets;

            var session = _sessions.CreateSession(client, characterId, characterId);
            session.Name = $"Player{characterId}";
            session.ZoneId = Zone;
            session.X = x;
            session.Z = Z;
            session.Hp = InterestWorld.FullHp;
            Register(session);
            return session;
        }

        public void Register(UserSession session) => _sessions.Regions.AddToRegion(session);

        public List<Packet> Received(UserSession session) => _received[session.CharacterId];

        public void Forget(UserSession session) => _received[session.CharacterId].Clear();

        public List<int> RegionListOf(UserSession viewer)
        {
            var list = Received(viewer).Single(packet =>
            {
                packet.ResetOffset();
                return packet.GetOpcode() == (byte)GameOpcodes.GS_REGIONCHANGE
                    && packet.ReadByte() == (byte)RegionListStage.List;
            });

            var ids = new List<int>();
            var count = list.ReadShort();
            for (var i = 0; i < count; i++)
                ids.Add(list.ReadInt());
            return ids;
        }

        public List<(byte Type, int CharacterId)> InOutOf(UserSession viewer)
        {
            var events = new List<(byte Type, int CharacterId)>();
            foreach (var packet in Received(viewer).Where(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_USER_INOUT))
            {
                packet.ResetOffset();
                var type = packet.ReadByte();
                _ = packet.ReadByte();
                events.Add((type, packet.ReadInt()));
            }

            return events;
        }

        public List<int> MoversSeenBy(UserSession viewer)
        {
            var movers = new List<int>();
            foreach (var packet in Received(viewer).Where(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MOVE))
            {
                packet.ResetOffset();
                movers.Add(packet.ReadInt());
            }

            return movers;
        }
    }
}
