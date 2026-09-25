using FluentAssertions;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Gameplay;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class ClientSettingsTests : GameTestBase
{
    private const byte SubGetLanguage = 1;
    private const byte SubSetLanguage = 2;

    [Fact]
    public async Task AdvertisingEffectBatchesTurnsThemOnWithoutAReply()
    {
        var (coordinator, session, client, sent) = CreateHarness();

        await coordinator.HandleAsync(client, Request(ClientSettingsPacketCoordinator.SubCapabilities,
            p => p.WriteUInt((uint)(ClientCapabilities.MoveBatch | ClientCapabilities.EffectBatch))));

        session.Interest.AcceptsMoveBatch.Should().BeTrue();
        session.Interest.AcceptsEffectBatch.Should().BeTrue();
        sent.Should().BeEmpty();
    }

    [Theory]
    [InlineData(500, 500)]
    [InlineData(0, 1)]
    [InlineData(60000, InterestSettings.MaxVisiblePlayerCap)]
    public async Task AnAnnouncedVisibleCapIsKeptWithinTheSupportedRange(int requested, int kept)
    {
        var (coordinator, session, client, sent) = CreateHarness();

        await coordinator.HandleAsync(client, Request(ClientSettingsPacketCoordinator.SubVisibleCap,
            p => p.WriteUShort((ushort)requested)));

        session.Interest.AnnouncedCap.Should().Be(kept);
        sent.Should().BeEmpty();
    }

    [Fact]
    public async Task ANewCapBringsTheNextVisibleRefreshForward()
    {
        var (coordinator, session, client, _) = CreateHarness();
        session.Interest.Visible.Reconcile(_ => [], refreshAt: long.MaxValue - 1, _ => { });

        await coordinator.HandleAsync(client, Request(ClientSettingsPacketCoordinator.SubVisibleCap, p => p.WriteUShort(300)));

        session.Interest.Visible.RefreshDue(new ManualClock().GetTimestamp()).Should().BeTrue();
    }

    private static Packet Request(byte sub, Action<Packet> body)
    {
        var packet = new Packet(GameOpcodes.GS_CLIENT_SETTINGS);
        packet.WriteByte(sub);
        body(packet);
        packet.ResetOffset();
        return packet;
    }

    [Fact]
    public async Task SetLanguage_StoresItOnTheSessionAndEchoesAcceptance()
    {
        var (coordinator, session, client, sent) = CreateHarness();

        await coordinator.HandleAsync(client, Request(SubSetLanguage, (byte)GameLanguage.Spanish));

        session.Language.Should().Be(GameLanguage.Spanish);
        var reply = sent.Should().ContainSingle().Subject;
        reply.GetOpcode().Should().Be((byte)GameOpcodes.GS_CLIENT_SETTINGS);
        reply.ReadByte().Should().Be(SubSetLanguage);
        reply.ReadByte().Should().Be(1);
        reply.ReadByte().Should().Be((byte)GameLanguage.Spanish);
    }

    [Fact]
    public async Task SetLanguage_NeverTriggersAFullCharacterSave()
    {
        var persister = Substitute.For<ICharacterStatePersister>();
        using var provider = CreateProvider(_ => { }, configureServices: services => services.AddSingleton(persister));
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        provider.GetRequiredService<SessionManager>().CreateSession(client, characterId: 2, accountId: 2);
        var coordinator = provider.GetRequiredService<IClientSettingsPacketCoordinator>();

        foreach (var language in new[] { GameLanguage.Spanish, GameLanguage.English, GameLanguage.Spanish })
            await coordinator.HandleAsync(client, Request(SubSetLanguage, (byte)language));

        await persister.DidNotReceiveWithAnyArgs().SaveAsync(default!, default);
    }

    [Fact]
    public async Task SetLanguage_RejectsALanguageTheServerDoesNotHaveAndKeepsTheCurrentOne()
    {
        var (coordinator, session, client, sent) = CreateHarness();
        session.Language = GameLanguage.Spanish;

        await coordinator.HandleAsync(client, Request(SubSetLanguage, 200));

        session.Language.Should().Be(GameLanguage.Spanish);
        var reply = sent.Should().ContainSingle().Subject;
        reply.ReadByte().Should().Be(SubSetLanguage);
        reply.ReadByte().Should().Be(0);
        reply.ReadByte().Should().Be((byte)GameLanguage.Spanish);
    }

    [Fact]
    public async Task GetLanguage_ReportsWhatTheSessionCarries()
    {
        var (coordinator, session, client, sent) = CreateHarness();
        session.Language = GameLanguage.Spanish;

        await coordinator.HandleAsync(client, Request(SubGetLanguage));

        var reply = sent.Should().ContainSingle().Subject;
        reply.ReadByte().Should().Be(SubSetLanguage);
        reply.ReadByte().Should().Be(1);
        reply.ReadByte().Should().Be((byte)GameLanguage.Spanish);
    }

    [Fact]
    public void ApplyToAccount_CarriesTheLanguageBackSoItSurvivesARestart()
    {
        var (_, session, _, _) = CreateHarness();
        session.Language = GameLanguage.Spanish;
        var account = new Account { Login = "tester", Password = "x" };

        new UserSessionCharacterMapper(TestItemRemap.None).ApplyToAccount(session, account);

        account.Language.Should().Be(GameLanguage.Spanish);
    }

    private static Packet Request(params byte[] payload)
    {
        var packet = new Packet(GameOpcodes.GS_CLIENT_SETTINGS);
        foreach (var value in payload)
            packet.WriteByte(value);
        return packet;
    }

    private static (
        IClientSettingsPacketCoordinator Coordinator,
        UserSession Session,
        IClient Client,
        List<Packet> Sent) CreateHarness()
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());

        var sent = new List<Packet>();
        client.SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                sent.Add(ClonePacket(callInfo.Arg<Packet>()));
                return Task.CompletedTask;
            });

        var sessionManager = new SessionManager();
        var session = sessionManager.CreateSession(client, characterId: 1, accountId: 1);

        var coordinator = new ClientSettingsPacketCoordinator(
            sessionManager,
            new InterestPolicy(Options.Create(new GameServerSettings()), new ManualClock()),
            Substitute.For<ILogger<ClientSettingsPacketCoordinator>>());

        return (coordinator, session, client, sent);
    }
}
