using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class ClassAndLevelCapTests : GameTestBase
{
    private const string Login = "player";
    private const short KarusKurianClass = 113;
    private const byte KarusKurianRace = 6;
    private const short KarusWarriorClass = 101;
    private const byte LevelCap = 80;
    private const long ExpPerLevel = 1000;

    [Fact]
    public async Task AKurianCharacterCanBeCreatedByDefault()
    {
        using var provider = CreateCreationProvider(kurianEnabled: true);

        var result = await CreateKurianAsync(provider);

        result.Should().Be((byte)CreateCharacterResult.Success);
    }

    [Fact]
    public async Task AKurianCharacterIsRefusedWhenTheClassIsDisabled()
    {
        using var provider = CreateCreationProvider(kurianEnabled: false);

        var result = await CreateKurianAsync(provider);

        result.Should().Be((byte)CreateCharacterResult.InvalidClass);
    }

    [Theory]
    [InlineData(KarusKurianClass, false)]
    [InlineData((short)115, false)]
    [InlineData((short)213, false)]
    [InlineData(KarusWarriorClass, true)]
    [InlineData((short)212, true)]
    public void ADisabledKurianLineRefusesEveryKurianTier(short classId, bool allowed)
    {
        var settings = new Configuration.PlayerSettings { KurianEnabled = false };

        settings.AllowsClass(classId).Should().Be(allowed);
    }

    [Fact]
    public async Task ExperienceStopsAtTheConfiguredLevelCap()
    {
        using var provider = CreateLevelProvider();
        var session = CreateSession(provider, level: LevelCap - 1);

        await provider.GetRequiredService<IPlayerProgressionService>()
            .ChangeExperienceAsync(session, ExpPerLevel * 5);

        session.Level.Should().Be(LevelCap);
        session.Experience.Should().Be(ExpPerLevel, "experience is held at the cap level's requirement");
    }

    [Fact]
    public async Task ALevelAboveTheCapIsRefused()
    {
        using var provider = CreateLevelProvider();
        var session = CreateSession(provider, level: 50);
        var progression = provider.GetRequiredService<IPlayerProgressionService>();

        await progression.SetLevelAsync(session, LevelCap + 1);
        session.Level.Should().Be(50);

        await progression.SetLevelAsync(session, LevelCap);
        session.Level.Should().Be(LevelCap);
    }

    private static async Task<byte> CreateKurianAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LibreKO.Common.Infrastructure.Persistence.AppDbContext>();
        var accountId = db.Accounts.Single(account => account.Login == Login).Id;

        var result = await provider.GetRequiredService<IPreGameService>().CreateCharacterAsync(
            accountId, 1, "Newcomer", KarusKurianRace, KarusKurianClass, 0, 0, 75, 65, 60, 50, 50);
        return result.ReadByte();
    }

    private static ServiceProvider CreateCreationProvider(bool kurianEnabled) => CreateProvider(
        db =>
        {
            db.Accounts.Add(new LibreKO.Common.Domain.Entities.Account
            {
                Login = Login,
                Password = "SECRET",
                Nation = AccountNation.Karus,
            });
            db.SaveChanges();
        },
        gameData =>
        {
            gameData.GetCoefficient(KarusKurianClass).Returns(new CoefficientData { ClassId = KarusKurianClass });
            gameData.GetStartPosition(Arg.Any<short>()).Returns(new StartPositionData { ZoneId = (short)ZoneId.Moradon });
        },
        settings => settings.Player.KurianEnabled = kurianEnabled);

    private static ServiceProvider CreateLevelProvider() => CreateProvider(
        _ => { },
        gameData => gameData.GetMaxExpForLevel(Arg.Any<byte>()).Returns(ExpPerLevel),
        settings => settings.Player.MaxLevel = LevelCap);

    private static UserSession CreateSession(ServiceProvider provider, byte level)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        client.SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var session = provider.GetRequiredService<SessionManager>().CreateSession(client, characterId: 920, accountId: 970);
        session.Name = "Capped";
        session.Class = KarusWarriorClass;
        session.Nation = AccountNation.Karus;
        session.Level = level;
        return session;
    }
}
