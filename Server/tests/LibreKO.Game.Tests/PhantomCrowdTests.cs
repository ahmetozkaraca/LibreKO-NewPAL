using FluentAssertions;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Common.Infrastructure.Persistence;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class PhantomCrowdTests : GameTestBase
{
    private const int AnchorId = 42;
    private const int FirstPhantom = 9000;
    private const byte Moradon = 21;
    private const float AnchorX = 400f;
    private const float AnchorZ = 300f;
    private const float Radius = 25f;
    private const short AnchorHp = 1500;
    private const short AnchorMp = 800;
    private const byte AnchorStat = 90;

    private static ServiceProvider Provider(bool enabled = true, Action<AppDbContext>? seed = null) =>
        CreateProvider(seed ?? (_ => { }), configureSettings: settings =>
        {
            settings.Phantoms.Enabled = enabled;
            settings.Phantoms.FirstId = FirstPhantom;
            settings.Phantoms.Radius = Radius;
        });

    private static UserSession Anchor(ServiceProvider provider)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var sessions = provider.GetRequiredService<SessionManager>();
        var anchor = sessions.CreateSession(client, AnchorId, AnchorId);
        anchor.Name = "Anchor";
        anchor.ZoneId = Moradon;
        anchor.X = AnchorX;
        anchor.Z = AnchorZ;
        anchor.Level = 60;
        anchor.Class = 106;
        anchor.MaxHp = AnchorHp;
        anchor.Hp = AnchorHp;
        anchor.MaxMp = AnchorMp;
        anchor.Strength = AnchorStat;
        anchor.Intelligence = AnchorStat;
        anchor.Inventory[InventoryConstants.RightHand].ItemId = 120050000;
        sessions.Regions.AddToRegion(anchor);
        return anchor;
    }

    [Fact]
    public async Task SummonedPhantomsJoinTheWorldAroundTheAnchorLookingLikeIt()
    {
        using var provider = Provider();
        var anchor = Anchor(provider);
        var crowd = provider.GetRequiredService<PhantomCrowd>();

        var made = await crowd.SummonAsync(anchor, 3);

        made.Should().Be(3);
        crowd.Count.Should().Be(3);
        var sessions = provider.GetRequiredService<SessionManager>();
        for (int id = FirstPhantom; id < FirstPhantom + 3; id++)
        {
            var phantom = sessions.GetByCharacterId(id);
            phantom.Should().NotBeNull();
            PhantomCrowd.IsPhantom(phantom!).Should().BeTrue();
            phantom!.ZoneId.Should().Be(Moradon);
            MathF.Sqrt(MathF.Pow(phantom.X - AnchorX, 2) + MathF.Pow(phantom.Z - AnchorZ, 2))
                .Should().BeLessThanOrEqualTo(Radius + 0.01f);
            phantom.Class.Should().Be(anchor.Class);
            phantom.Inventory[InventoryConstants.RightHand].ItemId.Should().Be(120050000);
            phantom.Hp.Should().BeGreaterThan((short)0, "a phantom must be alive to walk and cast");
            phantom.MaxMp.Should().BeGreaterThan((short)0, "a phantom must be able to pay for its heals");
            phantom.Strength.Should().Be(AnchorStat);
        }
    }

    [Fact]
    public async Task DismissingTheCrowdRemovesEveryPhantom()
    {
        using var provider = Provider();
        var anchor = Anchor(provider);
        var crowd = provider.GetRequiredService<PhantomCrowd>();
        await crowd.SummonAsync(anchor, 4);

        var removed = await crowd.DismissAllAsync();

        removed.Should().Be(4);
        crowd.Count.Should().Be(0);
        provider.GetRequiredService<SessionManager>().GetByCharacterId(FirstPhantom).Should().BeNull();
        provider.GetRequiredService<SessionManager>().GetByCharacterId(AnchorId).Should().NotBeNull();
    }

    [Fact]
    public async Task PhantomsStayOffWhenTheSettingIsOff()
    {
        using var provider = Provider(enabled: false);
        var anchor = Anchor(provider);
        var crowd = provider.GetRequiredService<PhantomCrowd>();

        (await crowd.SummonAsync(anchor, 5)).Should().Be(0);
        crowd.Enabled.Should().BeFalse();
        provider.GetRequiredService<IAdminPacketCoordinator>().IsOpenToEveryone("+crowd 5").Should().BeFalse();
    }

    [Fact]
    public async Task APhantomNeverOverwritesACharacterThatSharesItsId()
    {
        using var provider = Provider(seed: db => db.Characters.Add(new Character
        {
            Id = FirstPhantom,
            AccountId = 1,
            Name = "RealOne",
            Level = 12,
            Items = new byte[InventoryConstants.InventoryTotal * 8],
            SkillPointData = new byte[9],
        }));
        var anchor = Anchor(provider);
        var crowd = provider.GetRequiredService<PhantomCrowd>();
        await crowd.SummonAsync(anchor, 1);
        var phantom = provider.GetRequiredService<SessionManager>().GetAll().First(PhantomCrowd.IsPhantom);

        var saved = await provider.GetRequiredService<ICharacterStatePersister>().SaveAsync(phantom);

        saved.Should().BeFalse();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Characters.SingleAsync(c => c.Name == "RealOne");
        stored.Level.Should().Be(12);
    }

    [Fact]
    public async Task TheCrowdCommandSummonsAndDismissesForAnyPlayerWhenEnabled()
    {
        using var provider = Provider();
        var anchor = Anchor(provider);
        var admin = provider.GetRequiredService<IAdminPacketCoordinator>();
        var crowd = provider.GetRequiredService<PhantomCrowd>();

        admin.IsOpenToEveryone("+crowd 2").Should().BeTrue();
        await admin.HandleGmCommandAsync(anchor, "+crowd 2");
        crowd.Count.Should().Be(2);

        await admin.HandleGmCommandAsync(anchor, "+crowd off");
        crowd.Count.Should().Be(0);
    }

    [Fact]
    public void AStepMovesAtMostTheStrideAndStopsOnTheTarget()
    {
        var partial = PhantomWalker.Step(0, 0, 10, 0, 3);
        partial.Should().Be(new PhantomStep(3, 0, false));

        var arrive = PhantomWalker.Step(9, 0, 10, 0, 3);
        arrive.Should().Be(new PhantomStep(10, 0, true));
    }

    [Fact]
    public void RandomPointsStayInsideTheRadius()
    {
        var random = new Random(7);
        for (int i = 0; i < 500; i++)
        {
            var (x, z) = PhantomWalker.PointAround(AnchorX, AnchorZ, Radius, random);
            MathF.Sqrt(MathF.Pow(x - AnchorX, 2) + MathF.Pow(z - AnchorZ, 2)).Should().BeLessThanOrEqualTo(Radius + 0.01f);
        }
    }

    [Fact]
    public void FreeIdsSkipTakenOnesAndStopAtTheRangeEnd()
    {
        var taken = new HashSet<int> { 9001, 9003 };

        PhantomWalker.FreeIds(9000, 5, taken.Contains).Should().Equal(9000, 9002, 9004);
    }
}
