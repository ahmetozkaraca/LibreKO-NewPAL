using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Gameplay;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;

namespace LibreKO.Game.Protocol;

public interface IClientSettingsPacketCoordinator
{
    Task HandleAsync(IClient client, Packet packet);
}

public class ClientSettingsPacketCoordinator(
    SessionManager sessionManager,
    InterestPolicy interestPolicy,
    ILogger<ClientSettingsPacketCoordinator> logger) : IClientSettingsPacketCoordinator
{
    public const byte SubGetLanguage = 1;
    public const byte SubSetLanguage = 2;
    public const byte SubDisabledFeatures = 3;
    public const byte SubCapabilities = 4;
    public const byte SubVisibleCap = 5;

    private const int FewestVisiblePlayers = 1;

    public async Task HandleAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null || packet.RemainingBytes < 1)
            return;

        var sub = packet.ReadByte();
        switch (sub)
        {
            case SubGetLanguage:
                await client.SendPacket(ClientSettingsPacketWriter.Language(session.Language, accepted: true));
                return;

            case SubSetLanguage:
                await SetLanguageAsync(client, session, packet);
                return;

            case SubCapabilities:
                if (packet.RemainingBytes >= sizeof(uint))
                {
                    var capabilities = (ClientCapabilities)packet.ReadUInt();
                    session.Interest.AcceptsMoveBatch = capabilities.HasFlag(ClientCapabilities.MoveBatch);
                    session.Interest.AcceptsEffectBatch = capabilities.HasFlag(ClientCapabilities.EffectBatch);
                }
                return;

            case SubVisibleCap:
                if (packet.RemainingBytes >= sizeof(ushort))
                    AnnounceVisibleCap(session, packet.ReadUShort());
                return;

            default:
                logger.LogDebug("Unknown GS_CLIENT_SETTINGS sub-opcode {Sub} from {Name}", sub, session.Name);
                return;
        }
    }

    private void AnnounceVisibleCap(UserSession session, ushort requested)
    {
        session.Interest.AnnouncedCap = Math.Clamp((int)requested, FewestVisiblePlayers, InterestSettings.MaxVisiblePlayerCap);
        session.Interest.Visible.RefreshBy(interestPolicy.Now);
    }

    private async Task SetLanguageAsync(IClient client, UserSession session, Packet packet)
    {
        if (packet.RemainingBytes < 1)
            return;

        var requested = packet.ReadByte();
        if (!Enum.IsDefined(typeof(GameLanguage), requested))
        {
            logger.LogInformation(
                "{Name} asked for language {Requested}, which this server does not have; keeping {Current}",
                session.Name, requested, session.Language);
            await client.SendPacket(ClientSettingsPacketWriter.Language(session.Language, accepted: false));
            return;
        }

        var language = (GameLanguage)requested;
        if (language == session.Language)
        {
            await client.SendPacket(ClientSettingsPacketWriter.Language(language, accepted: true));
            return;
        }

        session.Language = language;

        logger.LogInformation("{Name} switched language to {Language}", session.Name, language);
        await client.SendPacket(ClientSettingsPacketWriter.Language(language, accepted: true));
    }
}
