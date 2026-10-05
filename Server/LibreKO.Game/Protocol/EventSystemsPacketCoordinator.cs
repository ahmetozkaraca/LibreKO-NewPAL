using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;

using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.Protocol;

public interface IEventSystemsPacketCoordinator
{
    Task HandleEventAsync(IClient client, Packet packet);
    Task HandleBattleEventAsync(IClient client, Packet packet);
    Task HandlePvpAsync(IClient client, Packet packet);
    Task HandleMapEventAsync(IClient client, Packet packet);
    Task OpenBattleZoneAsync(byte type, byte zone);
    Task CloseBattleZoneAsync();
    Task DeclareBattleWinnerAsync(byte winnerNation);
    Task AssignRivalAsync(UserSession player, UserSession rival);
    Task RemoveRivalAsync(UserSession player);
    Task UpdateAngerGaugeAsync(UserSession player, byte gauge);
    Task CheckRivalExpiryAsync(UserSession player);
    Task JoinTempleEventAsync(UserSession session);
}

public class EventSystemsPacketCoordinator(
    SessionManager sessionManager,
    IZoneTransitionService zoneTransitionService,
    EventSchedulerService eventSchedulerService,
    IViolationMonitor violationMonitor,
    IMonsterStoneService monsterStoneService,
    ILogger<EventSystemsPacketCoordinator> logger) : IEventSystemsPacketCoordinator
{
    private const byte TempleEventMonsterStone = 6;
    private const byte TempleEventJoin = 8;
    private const byte TempleEventDisband = 9;
    private const byte TempleRequestRefused = 0;
    private const byte TempleRequestAccepted = 1;
    private const short NoTempleZone = 0;

    private const byte BattleEventOpen = 1;
    private const byte BattleMapEventResult = 2;
    private const byte BattleEventResult = 3;
    private const byte BattleEventMaxUser = 4;
    private const byte BattleEventKillUser = 5;

    private const byte PvpAssignRival = 1;
    private const byte PvpRemoveRival = 2;
    private const byte PvpUpdateHelmet = 5;
    private const byte PvpResetHelmet = 6;

    private const int RivalryDurationSeconds = 300;
    private const byte MaxAngerGauge = 5;

    public async Task HandleEventAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null || packet.RemainingBytes < 1)
            return;

        var subOpcode = packet.ReadByte();
        if (session.Hp <= 0)
        {
            await RefuseWhileDeadAsync(session, subOpcode);
            return;
        }

        switch (subOpcode)
        {
            case TempleEventMonsterStone:
                if (packet.RemainingBytes >= sizeof(int))
                    await monsterStoneService.UseAsync(session, packet.ReadInt());
                break;

            case TempleEventJoin:
                await HandleTempleEventJoinAsync(session);
                break;

            case TempleEventDisband:
                await HandleTempleEventDisbandAsync(session);
                break;
        }
    }

    public async Task HandleBattleEventAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null || packet.RemainingBytes < 1)
            return;

        var subOpcode = packet.ReadByte();
        switch (subOpcode)
        {
            case BattleEventOpen:
                await HandleBattleEventOpenAsync(session);
                break;

            case BattleMapEventResult:
            case BattleEventResult:
            case BattleEventMaxUser:
            case BattleEventKillUser:
                violationMonitor.Report(session, ViolationKind.ForgedEvent,
                    $"claimed the server-only battle event {subOpcode}");
                break;

            default:
                logger.LogDebug("Unhandled battle event sub-opcode {Sub} from {Name}", subOpcode, session.Name);
                break;
        }
    }

    public Task HandlePvpAsync(IClient client, Packet packet)
    {
        // WIZ_PVP is server-to-client only (rival assign/remove/anger gauge).
        // The client should not send this opcode; silently ignore if it does.
        return Task.CompletedTask;
    }

    public async Task HandleMapEventAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null || packet.RemainingBytes < 1)
            return;

        var eventType = packet.ReadByte();
        var battle = sessionManager.Battle;

        Packet response;
        if (battle.IsBattleActive && session.ZoneId == BattleZoneManager.ZONE_BATTLE4)
        {
            response = EventPacketWriter.MapEventScores(
                eventType, (short)battle.KarusMonumentPoint, (short)battle.ElmoMonumentPoint);
        }
        else if (battle.IsBattleActive && session.ZoneId == BattleZoneManager.ZONE_BATTLE6)
        {
            response = EventPacketWriter.MapEventScores(
                eventType, battle.KarusDead, battle.ElmoradDead);
        }
        else
        {
            response = EventPacketWriter.MapEventEmpty();
        }

        await session.Client.SendPacket(response);
    }

    public async Task OpenBattleZoneAsync(byte type, byte zone)
    {
        var battle = sessionManager.Battle;
        if (!battle.OpenBattleZone(type, zone))
            return;

        var packet = EventPacketWriter.BattleZoneOpened(
            BattleEventOpen,
            type == BattleZoneManager.SNOW_BATTLEZONE_OPEN
                ? BattleZoneManager.SNOW_BATTLEZONE_OPEN
                : BattleZoneManager.BATTLEZONE_OPEN,
            zone);
        await sessionManager.BroadcastToAll(packet);
    }

    public async Task CloseBattleZoneAsync()
    {
        var battle = sessionManager.Battle;
        if (!battle.IsBattleActive)
            return;

        if (battle.SettleVictory(out var winner))
            await DeclareBattleWinnerAsync(winner);

        battle.CloseBattleZone();

        var packet = EventPacketWriter.BattleZoneClosed(
            BattleEventOpen, BattleZoneManager.BATTLEZONE_CLOSE);
        await sessionManager.BroadcastToAll(packet);
    }

    public async Task AssignRivalAsync(UserSession player, UserSession rival)
    {
        if (player.HasRival)
            return;

        player.RivalId = rival.CharacterId;
        player.RivalExpiryTime = DateTime.UtcNow.AddSeconds(RivalryDurationSeconds);

        var clanName = sessionManager.Knights.GetClan(rival.KnightsId)?.Name ?? string.Empty;
        await player.Client.SendPacket(EventPacketWriter.AssignRival(
            PvpAssignRival, rival.CharacterId, player.Money, player.Loyalty,
            clanName, rival.Name ?? string.Empty));
    }

    public async Task RemoveRivalAsync(UserSession player)
    {
        if (!player.HasRival)
            return;

        player.RivalId = -1;
        player.RivalExpiryTime = default;

        await player.Client.SendPacket(EventPacketWriter.PvpFlag(PvpRemoveRival));
    }

    public async Task UpdateAngerGaugeAsync(UserSession player, byte gauge)
    {
        player.AngerGauge = Math.Min(gauge, MaxAngerGauge);

        Packet packet;
        if (gauge == 0)
        {
            packet = EventPacketWriter.PvpFlag(PvpResetHelmet);
        }
        else
        {
            packet = EventPacketWriter.AngerGauge(
                PvpUpdateHelmet, player.AngerGauge,
                player.HasFullAngerGauge ? (byte)1 : (byte)0);
        }

        await player.Client.SendPacket(packet);
    }

    public async Task CheckRivalExpiryAsync(UserSession player)
    {
        if (!player.HasRival || DateTime.UtcNow < player.RivalExpiryTime)
            return;

        await RemoveRivalAsync(player);
    }

    public Task JoinTempleEventAsync(UserSession session) => HandleTempleEventJoinAsync(session);

    private async Task HandleTempleEventJoinAsync(UserSession session)
    {
        Packet packet;

        if (eventSchedulerService.TryJoinTempleEvent(session, out var reason))
        {
            packet = EventPacketWriter.TempleEvent(
                TempleEventJoin, TempleRequestAccepted, eventSchedulerService.TempleEventZone);
            logger.LogDebug("Player {Name} joined temple event zone {Zone}", session.Name, eventSchedulerService.TempleEventZone);
        }
        else
        {
            packet = EventPacketWriter.TempleEvent(TempleEventJoin, TempleRequestRefused, NoTempleZone);
            if (!string.IsNullOrEmpty(reason))
            {
                var noticePkt = ChatPacketWriter.SystemNotice((byte)session.Nation, reason);
                await session.Client.SendPacket(noticePkt);
            }
        }

        await session.Client.SendPacket(packet);
    }

    private async Task HandleTempleEventDisbandAsync(UserSession session)
    {
        eventSchedulerService.LeaveTempleEvent(session.CharacterId);

        if (session.InstanceReturn is { } returnPoint)
        {
            logger.LogInformation("Player {Name} left instance room {Room}. Warping to return point ({Zone}, {X}, {Z})",
                session.Name, session.Room, returnPoint.ZoneId, returnPoint.X, returnPoint.Z);
            await zoneTransitionService.EnterZoneAsync(
                session, returnPoint.ZoneId, returnPoint.X, returnPoint.Z, ZoneTransitionService.NoFee);
        }
        else if (CharacterReconnectZoneRepair.IsEventZone(session.ZoneId))
        {
            logger.LogInformation("Player {Name} left event from zone {Zone}. Warping to Moradon",
                session.Name, session.ZoneId);
            await zoneTransitionService.EnterZoneAsync(session, (byte)ZoneId.Moradon, 0f, 0f, ZoneTransitionService.NoFee);
        }

        await SendDisbandedAsync(session);
    }

    private async Task RefuseWhileDeadAsync(UserSession session, byte subOpcode)
    {
        switch (subOpcode)
        {
            case TempleEventJoin:
                await session.Client.SendPacket(EventPacketWriter.TempleEvent(TempleEventJoin, TempleRequestRefused, NoTempleZone));
                break;

            case TempleEventDisband:
                eventSchedulerService.LeaveTempleEvent(session.CharacterId);
                await SendDisbandedAsync(session);
                break;
        }
    }

    private static Task SendDisbandedAsync(UserSession session) =>
        session.Client.SendPacket(EventPacketWriter.TempleEvent(TempleEventDisband, TempleRequestAccepted, NoTempleZone));

    private async Task HandleBattleEventOpenAsync(UserSession session)
    {
        var battle = sessionManager.Battle;

        var secondsRemaining = battle.IsBattleActive
            ? (int)Math.Max(0, (battle.BattleDuration - battle.GetElapsedTime()).TotalSeconds)
            : 0;

        var packet = EventPacketWriter.BattleZoneState(
            BattleEventOpen, battle.BattleOpen, battle.BattleZone, secondsRemaining);

        await session.Client.SendPacket(packet);
    }

    public async Task DeclareBattleWinnerAsync(byte winnerNation)
    {
        var winnerPacket = EventPacketWriter.BattleDeclare(
            BattleEventResult, BattleZoneManager.DECLARE_WINNER, winnerNation);
        await sessionManager.BroadcastToAll(winnerPacket);

        var loserPacket = EventPacketWriter.BattleDeclare(
            BattleEventResult, BattleZoneManager.DECLARE_LOSER,
            winnerNation == (byte)AccountNation.Karus
                ? (byte)AccountNation.ElMorad
                : (byte)AccountNation.Karus);
        await sessionManager.BroadcastToAll(loserPacket);
    }

}
