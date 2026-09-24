using FluentAssertions;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;

namespace LibreKO.Game.Tests;

public class MovementTierTests
{
    private const float Z = 100f;
    private const float MoverX = 97f;
    private const float NearX = 107f;
    private const float MidX = 157f;
    private const float FarX = 191f;
    private const int Seconds = 3;
    private const int TicksPerSecond = 10;

    private static InterestWorld TieredWorld() => new(interest =>
    {
        interest.TieredMovement = true;
        interest.NearDistance = 40f;
        interest.MidDistance = 90f;
        interest.MidRateHz = 4f;
        interest.FarRateHz = 1f;
    });

    [Fact]
    public void TheDefaultSettingsKeepRetailBroadcasting()
    {
        var world = new InterestWorld();

        world.Policy.ShapesPlayerMoves.Should().BeFalse();
        world.Policy.ShapesNpcMoves.Should().BeFalse();
        world.Policy.CapsPlayers.Should().BeFalse();
    }

    [Fact]
    public void WithoutTiersEveryViewerGetsEveryMove()
    {
        var world = new InterestWorld();
        var mover = world.Join(1, MoverX, Z);
        var far = world.Join(2, FarX, Z);

        MoveFor(world, mover, Seconds);

        world.PlayerMovesOf(far, mover).Should().HaveCount(Seconds * TicksPerSecond);
    }

    [Fact]
    public void TheIntervalFollowsTheDistanceTier()
    {
        var world = TieredWorld();
        var frequency = world.Clock.TimestampFrequency;

        world.Policy.IntervalFor(Squared(NearX - MoverX), fullRate: false).Should().Be(InterestPolicy.EveryUpdate);
        world.Policy.IntervalFor(Squared(MidX - MoverX), fullRate: false).Should().Be(frequency / 4);
        world.Policy.IntervalFor(Squared(FarX - MoverX), fullRate: false).Should().Be(frequency);
        world.Policy.IntervalFor(Squared(FarX - MoverX), fullRate: true).Should().Be(InterestPolicy.EveryUpdate);
    }

    [Fact]
    public void FarViewersGetFewerUpdatesThanNearOnes()
    {
        var world = TieredWorld();
        var mover = world.Join(1, MoverX, Z);
        var near = world.Join(2, NearX, Z);
        var mid = world.Join(3, MidX, Z);
        var far = world.Join(4, FarX, Z);

        MoveFor(world, mover, Seconds);

        world.PlayerMovesOf(near, mover).Should().HaveCount(Seconds * TicksPerSecond);
        world.PlayerMovesOf(mid, mover).Should().HaveCountGreaterThanOrEqualTo(Seconds * 4 - 1)
            .And.HaveCountLessThanOrEqualTo(Seconds * 4 + 1);
        world.PlayerMovesOf(far, mover).Should().HaveCountGreaterThanOrEqualTo(Seconds)
            .And.HaveCountLessThanOrEqualTo(Seconds + 1);
    }

    [Fact]
    public void AStopReachesEveryViewerAtOnce()
    {
        var world = TieredWorld();
        var mover = world.Join(1, MoverX, Z);
        var far = world.Join(2, FarX, Z);

        InterestWorld.Move(mover, MoverX);
        world.Tick();
        InterestWorld.Move(mover, MoverX + 1);
        world.Tick();
        InterestWorld.Move(mover, MoverX + 2, WorldMovementService.MoveEchoFinish);
        world.Tick();

        world.PlayerMovesOf(far, mover).Last().Should().Be(((ushort)((MoverX + 2) * 10), WorldMovementService.MoveEchoFinish));
    }

    [Fact]
    public void AFarViewerStillGetsTheLastPositionOnceItIsDue()
    {
        var world = TieredWorld();
        var mover = world.Join(1, MoverX, Z);
        var far = world.Join(2, FarX, Z);

        InterestWorld.Move(mover, MoverX);
        world.Tick();
        InterestWorld.Move(mover, MoverX + 3);
        world.Tick();
        world.PlayerMovesOf(far, mover).Should().ContainSingle("the second move is not due for a far viewer yet");

        for (var i = 0; i < TicksPerSecond; i++)
            world.Tick();

        world.PlayerMovesOf(far, mover).Should().HaveCount(2);
        world.PlayerMovesOf(far, mover).Last().X.Should().Be((ushort)((MoverX + 3) * 10));
        mover.Interest.Fanout.Deferred.Should().BeFalse();
    }

    [Fact]
    public void ASettledMoverNeverDeliversAStaleMoveLater()
    {
        var world = TieredWorld();
        var mover = world.Join(1, MoverX, Z);
        var far = world.Join(2, FarX, Z);

        InterestWorld.Move(mover, MoverX);
        world.Tick();
        InterestWorld.Move(mover, MoverX + 3);
        world.Tick();
        mover.Interest.Fanout.Settle();

        for (var i = 0; i < TicksPerSecond * 2; i++)
            world.Tick();

        world.PlayerMovesOf(far, mover).Should().ContainSingle("a warp or zone change replaces the deferred move");
    }

    [Fact]
    public void PartyMembersGetEveryUpdateFromAfar()
    {
        var world = TieredWorld();
        var mover = world.Join(1, MoverX, Z);
        var partner = world.Join(2, FarX, Z);
        mover.PartyIndex = 7;
        partner.PartyIndex = 7;

        MoveFor(world, mover, Seconds);

        world.PlayerMovesOf(partner, mover).Should().HaveCount(Seconds * TicksPerSecond);
    }

    [Fact]
    public void TheViewersTargetMovesAtFullRate()
    {
        var world = TieredWorld();
        var mover = world.Join(1, MoverX, Z);
        var hunter = world.Join(2, FarX, Z);
        world.Policy.NoteTarget(hunter, mover.CharacterId);

        InterestWorld.Move(mover, MoverX);
        world.Tick();
        InterestWorld.Move(mover, MoverX + 1);
        world.Tick();

        world.PlayerMovesOf(hunter, mover).Should().HaveCount(2);
    }

    [Fact]
    public void AMoverTargetingTheViewerMovesAtFullRate()
    {
        var world = TieredWorld();
        var mover = world.Join(1, MoverX, Z);
        var prey = world.Join(2, FarX, Z);
        world.Policy.NoteTarget(mover, prey.CharacterId);

        InterestWorld.Move(mover, MoverX);
        world.Tick();
        InterestWorld.Move(mover, MoverX + 1);
        world.Tick();

        world.PlayerMovesOf(prey, mover).Should().HaveCount(2);
    }

    [Fact]
    public void AnAttackerMovesAtFullRateUntilTheMemoryFades()
    {
        var world = TieredWorld();
        var attacker = world.Join(1, MoverX, Z);
        var victim = world.Join(2, FarX, Z);
        world.Policy.NoteAttack(attacker, victim);

        world.Policy.IsFullRate(victim, attacker, world.Policy.Now).Should().BeTrue();

        world.Clock.Advance(TimeSpan.FromSeconds(10));
        world.Policy.IsFullRate(victim, attacker, world.Policy.Now).Should().BeFalse();
    }

    [Fact]
    public void ADeadMoverSendsNothing()
    {
        var world = TieredWorld();
        var mover = world.Join(1, MoverX, Z);
        var near = world.Join(2, NearX, Z);

        InterestWorld.Move(mover, MoverX);
        mover.ApplyDamage(InterestWorld.FullHp);
        world.Tick();

        world.PlayerMovesOf(near, mover).Should().BeEmpty();
    }

    [Fact]
    public async Task NpcMovesAreTieredAndTheirLastPositionCatchesUp()
    {
        var world = TieredWorld();
        var near = world.Join(1, NearX, Z);
        var far = world.Join(2, FarX, Z);
        var npc = world.Spawn(MoverX, Z);

        for (var step = 0; step < 4; step++)
        {
            npc.X = MoverX + step;
            await world.Fanout.PublishNpcMoveAsync(npc, moveRate: 20);
            world.Clock.Advance(TimeSpan.FromMilliseconds(250));
        }

        world.NpcMovesOf(near, npc).Should().HaveCount(4);
        world.NpcMovesOf(far, npc).Should().ContainSingle();

        world.Clock.Advance(TimeSpan.FromSeconds(1));
        world.Fanout.FlushPlayers();

        world.NpcMovesOf(far, npc).Should().HaveCount(2);
        world.NpcMovesOf(far, npc).Last().Should().Be(npc.GetPosX);
    }

    [Fact]
    public async Task AnNpcChasingTheViewerMovesAtFullRate()
    {
        var world = TieredWorld();
        var prey = world.Join(1, FarX, Z);
        var npc = world.Spawn(MoverX, Z);
        npc.TargetUserId = prey.CharacterId;

        for (var step = 0; step < 4; step++)
        {
            npc.X = MoverX + step;
            await world.Fanout.PublishNpcMoveAsync(npc, moveRate: 20);
            world.Clock.Advance(TimeSpan.FromMilliseconds(250));
        }

        world.NpcMovesOf(prey, npc).Should().HaveCount(4);
    }

    [Fact]
    public async Task ADeadNpcIsNeverCaughtUp()
    {
        var world = TieredWorld();
        var far = world.Join(1, FarX, Z);
        var npc = world.Spawn(MoverX, Z);

        await world.Fanout.PublishNpcMoveAsync(npc, moveRate: 20);
        world.Clock.Advance(TimeSpan.FromMilliseconds(250));
        npc.X = MoverX + 1;
        await world.Fanout.PublishNpcMoveAsync(npc, moveRate: 20);
        npc.ApplyDamage(InterestWorld.FullHp);

        world.Clock.Advance(TimeSpan.FromSeconds(2));
        world.Fanout.FlushPlayers();

        world.NpcMovesOf(far, npc).Should().ContainSingle();
    }

    private static void MoveFor(InterestWorld world, UserSession mover, int seconds)
    {
        for (var tick = 0; tick < seconds * TicksPerSecond; tick++)
        {
            InterestWorld.Move(mover, MoverX + tick % 2);
            world.Tick();
        }
    }

    private static float Squared(float distance) => distance * distance;
}
