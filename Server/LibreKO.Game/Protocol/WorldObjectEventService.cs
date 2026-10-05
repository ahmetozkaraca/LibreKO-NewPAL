using LibreKO.Common.Domain.Services;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Startup;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;

using LibreKO.Game.Protocol.Writers;

using LibreKO.Common.Enums;

namespace LibreKO.Game.Protocol;

public interface IWorldObjectEventService
{
    Task HandleObjectEventAsync(IClient client, Packet packet);
}

public class WorldObjectEventService(
    SessionManager sessionManager,
    IWorldMovementService worldMovementService,
    IGameDataService gameDataService,
    ILogger<WorldObjectEventService> logger) : IWorldObjectEventService
{
    private const byte ObjectEventFailed = 0;
    private const byte ObjectEventSucceeded = 1;

    private const int ObjectEventBodySize = 6;
    private const float MaxObjectRange = 10.0f;

    private const byte ObjectBind = 0;
    private const byte ObjectGate = 1;
    private const byte ObjectGateLever = 3;
    private const byte ObjectFlagLever = 4;
    private const short NoCastleOwner = 0;
    private const byte ObjectWarpGate = 5;
    private const byte ObjectRemoveBind = 7;
    private const byte ObjectAnvil = 8;

    private const int GateClosed = 0;
    private const int GateOpened = 1;

    public async Task HandleObjectEventAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null || session.Hp <= 0 || packet.RemainingBytes < ObjectEventBodySize)
            return;

        var objectIndex = packet.ReadShort();
        _ = packet.ReadInt();
        var objectEvent = sessionManager.Maps?.GetObjectEvent(session.ZoneId, objectIndex);

        var success = false;
        if (objectEvent == null)
        {
            logger.LogDebug(
                "Object event {Index} not found in zone {Zone} for {Name}",
                objectIndex, session.ZoneId, session.Name);
        }
        else
        {
            if (!Reach.Within(session, objectEvent.PosX, objectEvent.PosZ, MaxObjectRange))
            {
                logger.LogDebug(
                    "Object event {Index} type {Type} out of range for {Name}: player=({PlayerX},{PlayerZ}) object=({ObjectX},{ObjectZ})",
                    objectIndex, objectEvent.Type, session.Name, session.X, session.Z, objectEvent.PosX, objectEvent.PosZ);
            }
            else
            {
                switch (objectEvent.Type)
                {
                    case ObjectBind:
                    case ObjectRemoveBind:
                        success = await HandleBindObjectEventAsync(session, objectEvent);
                        break;

                    case ObjectGate:
                        success = await HandleGateObjectEventAsync(session, objectEvent);
                        break;

                    case ObjectGateLever:
                    case ObjectFlagLever:
                    {
                        if (objectEvent.Belong != 0 && objectEvent.Belong != (int)session.Nation)
                            break;

                        if (!MayWorkDelosLever(session))
                            break;

                        var gateNpc = sessionManager.Regions.GetNpcByProtoId(session.Room, session.ZoneId, objectEvent.ControlNpcId);
                        if (gateNpc != null)
                        {
                            if (sessionManager.Regions.GetNpcByProtoId(
                                    session.Room, session.ZoneId, (short)GameServerBootstrapper.ResolveObjectEventNpcId(objectEvent))
                                    is { } leverNpc
                                && leverNpc.UniqueId != gateNpc.UniqueId)
                            {
                                await ToggleGateAsync(leverNpc, (byte)objectEvent.Type);
                            }
                            await ToggleGateAsync(gateNpc, ObjectGate);
                            success = true;
                        }
                        break;
                    }

                    case ObjectWarpGate:
                        success = await HandleWarpGateObjectEventAsync(session, objectEvent);
                        if (success)
                            return;
                        break;

                    case ObjectAnvil:
                        await SendAnvilRequestAsync(session, objectEvent.Index);
                        return;
                }
            }
        }

        if (success)
            return;

        await client.SendPacket(MiscPacketWriter.ObjectEventResult(
            objectEvent != null ? (byte)objectEvent.Type : (byte)0, ObjectEventFailed));
    }

    private bool MayWorkDelosLever(UserSession session)
    {
        if (session.ZoneId != (short)ZoneId.Delos || session.IsGM)
            return true;

        var owner = gameDataService.SiegeWarfare?.MasterKnights ?? NoCastleOwner;
        return owner != NoCastleOwner && session.KnightsId == owner;
    }

    private async Task<bool> HandleBindObjectEventAsync(UserSession session, ObjectEvent objectEvent)
    {
        if (objectEvent.Belong != 0 && objectEvent.Belong != (int)session.Nation)
            return false;

        session.Quest.BindPoint = objectEvent.Index;
        logger.LogDebug("{Name} bind point changed to {BindPoint} in zone {Zone}", session.Name, objectEvent.Index, session.ZoneId);

        await session.Client.SendPacket(MiscPacketWriter.ObjectEventResult(
            (byte)objectEvent.Type, ObjectEventSucceeded));
        return true;
    }

    private async Task<bool> HandleGateObjectEventAsync(UserSession session, ObjectEvent objectEvent)
    {
        var gateNpc = sessionManager.Regions.GetNpcByProtoId(
            session.Room, session.ZoneId, (short)GameServerBootstrapper.ResolveObjectEventNpcId(objectEvent));
        if (gateNpc == null || (byte)gateNpc.Nation != (byte)session.Nation)
            return false;

        await ToggleGateAsync(gateNpc, ObjectGate);
        return true;
    }

    private async Task<bool> HandleWarpGateObjectEventAsync(UserSession session, ObjectEvent objectEvent)
    {
        if (objectEvent.Belong != 0 && objectEvent.Belong != (int)session.Nation)
            return false;

        if (session.ZoneId != (byte)session.Nation && session.ZoneId <= 2)
            return false;

        var warps = sessionManager.Maps?.GetWarpGateList(session.ZoneId, objectEvent);
        if (warps == null || warps.Count == 0)
            return false;

        var entries = warps
            .Select(warp => new WarpListEntry(
                warp.WarpId,
                warp.Name,
                warp.Announce,
                warp.Zone,
                WarpListPacketWriter.NoUserLimit,
                (int)warp.Fee))
            .ToList();

        var source = new GateWarpSource(
            session.ZoneId, objectEvent.PosX, objectEvent.PosZ, MaxObjectRange + Reach.LatencyAllowance);
        await worldMovementService.OfferWarpListAsync(session, source, entries);
        return true;
    }

    private async Task ToggleGateAsync(NpcInstance gateNpc, byte objectType)
    {
        gateNpc.WithLock(gate => gate.GateOpen = gate.GateOpen != GateClosed ? GateClosed : GateOpened);
        await BroadcastGateFlagAsync(gateNpc, objectType);
    }

    private async Task BroadcastGateFlagAsync(NpcInstance npc, byte objectType)
    {
        var packet = MiscPacketWriter.ObjectGateFlag(objectType, npc.UniqueId, npc.GateOpen != 0);
        await sessionManager.Regions.BroadcastFromNpc(npc, packet);
    }

    private static async Task SendAnvilRequestAsync(UserSession session, int anvilId)
    {
        var result = ItemUpgradePacketWriter.AnvilOpen(anvilId);
        await session.Client.SendPacket(result);
    }
}
