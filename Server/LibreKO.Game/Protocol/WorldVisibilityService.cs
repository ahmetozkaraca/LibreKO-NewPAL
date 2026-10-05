using LibreKO.Common.Enums;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.Protocol;

public interface IWorldVisibilityService
{
    Task HandleReqUserInAsync(IClient client, Packet packet);
    Task SendNearbyUsersToClientAsync(UserSession session);
    Task SendRegionUserListAsync(UserSession session);
    Task SendNpcRegionListAsync(UserSession session);
    Task HandleReqNpcInAsync(IClient client, Packet packet);
    Task HandleRegionChangeAsync(IClient client);
    Task HandleNpcRegionAsync(IClient client);
    Task HandleBottomUserListAsync(IClient client, Packet packet);
    Task BroadcastUserLookChangeAsync(UserSession session, byte slot, int itemId, short durability);
    Task BroadcastDisplayTitleAsync(UserSession session);
    Task BroadcastUserInOutAsync(UserSession session, InOutType type);
    Task ResendUserRecordAsync(UserSession session);
    Task BroadcastRegionTransitionAsync(UserSession session, int oldRegionX, int oldRegionZ);
    Task ShowToAsync(UserSession user, IReadOnlyCollection<UserSession> viewers);
    Task HideFromAsync(UserSession user, IReadOnlyCollection<UserSession> viewers);
    void RefreshVisiblePlayers(UserSession viewer, long pass);
}

public class WorldVisibilityService(
    SessionManager sessionManager,
    IPlayerInspectService playerInspectService,
    IMerchantLifecycleService merchantLifecycleService,
    InterestPolicy interestPolicy,
    MovementFanout movementFanout,
    ILogger<WorldVisibilityService> logger) : IWorldVisibilityService
{
    [ThreadStatic]
    private static HashSet<int>? t_seen;

    [ThreadStatic]
    private static List<UserSession>? t_around;

    [ThreadStatic]
    private static HashSet<UserSession>? t_oldNearby;

    public async Task HandleReqUserInAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null)
            return;

        var nearbyUsers = VisibleUsersAround(session);
        var payloadBytes = packet.RemainingBytes;

        if (packet.RemainingBytes < 2)
        {
            logger.LogDebug("REQ_USER_IN from {Name}: no count, sending {N} nearby", session.Name, nearbyUsers.Count);
            await SendShownUsersAsync(session, nearbyUsers);
            return;
        }

        var requestedCount = packet.ReadUShort();
        logger.LogDebug(
            "REQ_USER_IN from {Name}: count={Count} payloadBytes={PayloadBytes} nearbyCount={NearbyCount} nearbyIds=[{NearbyIds}]",
            session.Name,
            requestedCount,
            payloadBytes,
            nearbyUsers.Count,
            string.Join(",", nearbyUsers.Select(u => u.CharacterId)));

        if (requestedCount == 0)
        {
            await SendUserSnapshotAsync(session, []);
            return;
        }

        if (requestedCount > 1000)
            requestedCount = 1000;

        var nearbyUsersById = new Dictionary<int, UserSession>(nearbyUsers.Count);
        foreach (var user in nearbyUsers)
            nearbyUsersById[user.CharacterId] = user;

        var requestedUsers = new List<UserSession>();
        var requestedIds = new List<int>();
        for (var index = 0; index < requestedCount && packet.RemainingBytes >= 4; index++)
        {
            var userId = packet.ReadInt();
            requestedIds.Add(userId);
            if (nearbyUsersById.TryGetValue(userId, out var nearby))
                requestedUsers.Add(nearby);
        }

        logger.LogDebug(
            "REQ_USER_IN from {Name}: requestedIds=[{ReqIds}] matched={Matched}/{Requested} remainingAfterRead={Rem}",
            session.Name,
            string.Join(",", requestedIds),
            requestedUsers.Count,
            requestedCount,
            packet.RemainingBytes);

        await SendShownUsersAsync(session, requestedUsers);
    }

    public async Task SendNearbyUsersToClientAsync(UserSession session)
    {
        logger.LogDebug("SendNearbyUsers for {Name} zone={Zone} pos=({X},{Z}) region=({RX},{RZ})",
            session.Name, session.ZoneId, session.X, session.Z, session.RegionX, session.RegionZ);

        var nearbyUsers = VisibleUsersAround(session);
        var nearbyNpcs = sessionManager.Regions.GetNearbyNpcs(session)
            .Where(ShouldIncludeNpc)
            .ToList();

        if (interestPolicy.TracksVisibility)
            ReconcileShown(session, nearbyUsers, change =>
            {
                SendRemoved(session, change);
                Enqueue(session, UserSnapshotPackets(session, [.. change.Shown]));
            });
        else
            await SendUserSnapshotAsync(session, nearbyUsers);

        await SendNpcSnapshotAsync(session, nearbyNpcs);

        logger.LogDebug("Sent {UserCount} users and {NpcCount} NPCs to {Name}", nearbyUsers.Count, nearbyNpcs.Count, session.Name);
    }

    private Packet? StallsInView(IReadOnlyCollection<UserSession> nearbyUsers)
    {
        var stalls = nearbyUsers
            .Where(user => user.Trade.IsMerchanting)
            .Select(merchantLifecycleService.StallOwnerOf)
            .ToList();

        return stalls.Count == 0 ? null : MerchantPacketWriter.StallsInView(MerchantInOut.StallsInView, stalls);
    }

    public async Task HandleReqNpcInAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null)
            return;

        var nearbyNpcs = sessionManager.Regions.GetNearbyNpcs(session)
            .Where(ShouldIncludeNpc)
            .ToList();

        if (packet.RemainingBytes < 2)
        {
            await SendNpcSnapshotAsync(session, nearbyNpcs);
            return;
        }

        var count = packet.ReadUShort();
        logger.LogDebug("REQ_NPC_IN from {Name}: count={Count}", session.Name, count);
        if (count == 0)
        {
            await SendNpcSnapshotAsync(session, []);
            return;
        }

        if (count > 1000)
            count = 1000;

        var nearbyNpcsById = new Dictionary<int, NpcInstance>(nearbyNpcs.Count);
        foreach (var nearbyNpc in nearbyNpcs)
            nearbyNpcsById[nearbyNpc.UniqueId] = nearbyNpc;

        var requestedNpcs = new List<NpcInstance>();
        for (var index = 0; index < count && packet.RemainingBytes >= 4; index++)
        {
            var npcUniqueId = packet.ReadInt();
            if (nearbyNpcsById.TryGetValue(npcUniqueId, out var npc))
                requestedNpcs.Add(npc);
        }

        await SendNpcSnapshotAsync(session, requestedNpcs);
        logger.LogDebug("  Sent {Sent}/{Count} NPC_IN responses", requestedNpcs.Count, count);
    }

    public async Task HandleRegionChangeAsync(IClient client)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null)
            return;

        await SendRegionUserListAsync(session);
    }

    public async Task HandleNpcRegionAsync(IClient client)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null)
            return;

        await SendNpcRegionListAsync(session);
    }

    public async Task SendNpcRegionListAsync(UserSession session)
    {
        var npcs = sessionManager.Regions.GetNearbyNpcs(session)
            .Where(ShouldIncludeNpc)
            .ToList();

        logger.LogDebug("NPC_REGION for {Name}: {Count} nearby NPCs in zone {Zone} region ({RX},{RZ})",
            session.Name, npcs.Count, session.ZoneId, session.RegionX, session.RegionZ);

        if (npcs.Count > 0 && npcs.Count <= 10)
        {
            foreach (var n in npcs)
                logger.LogDebug("  NPC uid={UniqueId} npcId={NpcId} '{Name}' at ({X},{Z}) region ({RX},{RZ})",
                    n.UniqueId, n.NpcId, n.Name, n.X, n.Z, n.RegionX, n.RegionZ);
        }

        if (npcs.Count > VisibilityPacketWriter.RegionListMax)
            logger.LogWarning(
                "NPC_REGION for {Name} in zone {Zone} has {Count} NPCs; only the first {Max} are listed",
                session.Name, session.ZoneId, npcs.Count, VisibilityPacketWriter.RegionListMax);

        var result = VisibilityPacketWriter.NpcRegion(
            npcs.Select(npc => npc.UniqueId).ToList());

        await session.Client.SendPacket(result.CompressIfNeeded());
    }

    public async Task SendRegionUserListAsync(UserSession session)
    {
        var nearbyUsers = interestPolicy.TracksVisibility
            ? VisibleUsersAround(session, Around())
            : VisibleUsersAround(session);

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug(
                "REGIONCHANGE → {Name}: {Count} nearby users [{Names}] in zone {Zone} region ({RX},{RZ}) at pos ({X},{Z})",
                session.Name, nearbyUsers.Count,
                string.Join(",", nearbyUsers.Select(u => $"{u.Name}#{u.CharacterId}")),
                session.ZoneId, session.RegionX, session.RegionZ, session.X, session.Z);

        if (interestPolicy.TracksVisibility)
        {
            ReconcileShown(session, nearbyUsers, change =>
            {
                Enqueue(session, RegionUserListPackets([.. change.Shown.Select(shown => shown.CharacterId)]));
                ShowBeyondRegionList(session, change);
            });
            return;
        }

        if (nearbyUsers.Count > VisibilityPacketWriter.RegionListMax)
            logger.LogWarning(
                "REGIONCHANGE for {Name} in zone {Zone} has {Count} users; only the first {Max} are listed",
                session.Name, session.ZoneId, nearbyUsers.Count, VisibilityPacketWriter.RegionListMax);

        foreach (var packet in RegionUserListPackets([.. nearbyUsers.Select(nearby => nearby.CharacterId)]))
            await session.Client.SendPacket(packet);
    }

    private void ShowBeyondRegionList(UserSession viewer, VisibleChange change)
    {
        if (change.Shown.Count <= VisibilityPacketWriter.RegionListMax)
            return;

        var listed = new HashSet<int>(VisibilityPacketWriter.RegionListMax);
        for (var index = 0; index < VisibilityPacketWriter.RegionListMax; index++)
            listed.Add(change.Shown[index].CharacterId);

        foreach (var user in change.Added)
        {
            if (!listed.Contains(user.CharacterId))
                Enqueue(viewer, AppearancePackets(user, BuildUserInOutPacket(user, InOutType.In)));
        }
    }

    private static Packet[] RegionUserListPackets(IReadOnlyCollection<int> characterIds) =>
    [
        VisibilityPacketWriter.RegionChangeClear(),
        VisibilityPacketWriter.RegionChangeList(characterIds).CompressIfNeeded(),
        VisibilityPacketWriter.RegionChangeEnd(),
    ];

    private const byte BottomUserListHeaderSub = 1;

    private const float BottomUserListMaxDistanceSq = 300f;
    private const int BottomUserListMaxResults = 800;

    public async Task HandleBottomUserListAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null || packet.RemainingBytes < sizeof(byte)) return;

        var subOpcode = packet.ReadByte();

        switch ((PlayerInspectSubOpcode)subOpcode)
        {
            case PlayerInspectSubOpcode.Detail:
                await playerInspectService.HandleUserInformationAsync(session, packet);
                return;

            case PlayerInspectSubOpcode.Equipment:
                await playerInspectService.HandleEquipmentViewAsync(session, packet);
                return;

            case PlayerInspectSubOpcode.Nearby:
            case PlayerInspectSubOpcode.NearbyAll:
                break;

            default:
                return;
        }

        await SendBottomUserListHeaderAsync(session);
        await SendBottomUserListAsync(session, subOpcode);
    }

    private static Task SendBottomUserListHeaderAsync(UserSession session)
    {
        var header = VisibilityPacketWriter.BottomUserListHeader(
            BottomUserListHeaderSub, session.ZoneId, 0);
        return session.Client.SendPacket(header);
    }

    private async Task SendBottomUserListAsync(UserSession session, byte subOpcode)
    {
        var nearbyUsers = GetBottomUserListCandidates(session);

        var entries = nearbyUsers
            .Select(user => new VisibilityPacketWriter.BottomUserEntry(
                user.Name, (byte)user.Nation,
                (short)(user.X * 10), (short)(user.Z * 10),
                user.KnightsId))
            .ToList();

        var result = VisibilityPacketWriter.BottomUserList(subOpcode, session.ZoneId, entries);
        await session.Client.SendPacket(result.CompressIfNeeded());
    }

    private List<UserSession> GetBottomUserListCandidates(UserSession session)
    {
        return sessionManager.GetAll()
            .Where(u => u.ZoneId == session.ZoneId
                        && u.CharacterId != session.CharacterId
                        && (session.IsGM || !u.IsGM)
                        && StealthSight.CanSee(session, u))
            .Select(u => (User: u, DistSq: SquaredDistance(session, u)))
            .Where(x => session.IsGM || x.DistSq <= BottomUserListMaxDistanceSq)
            .OrderBy(x => x.DistSq)
            .Take(BottomUserListMaxResults)
            .Select(x => x.User)
            .ToList();
    }

    private static float SquaredDistance(UserSession a, UserSession b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    public async Task BroadcastUserLookChangeAsync(UserSession session, byte slot, int itemId, short durability)
    {
        // Allow real equipment slots (0..SlotMax-1) and cospre visual slots
        // (CospreStart..CospreStart+CospreMax-1). Other inventory positions
        // are not visually represented and shouldn't trigger a look-change broadcast.
        var inEquipment = slot < InventoryConstants.SlotMax;
        var inCospre = slot >= InventoryConstants.CospreStart
            && slot < InventoryConstants.CospreStart + InventoryConstants.CospreMax;
        if (!inEquipment && !inCospre)
            return;

        var result = VisibilityPacketWriter.LookChange(
            session.CharacterId, slot, itemId, (ushort)durability);
        await sessionManager.Regions.SendToRegion(session, result);
    }

    public async Task BroadcastDisplayTitleAsync(UserSession session)
    {
        var packet = AchievementPacketWriter.TitleChanged(
            session.CharacterId, session.DisplayTitleId);
        await session.Client.SendPacket(packet);
        await sessionManager.Regions.SendToRegion(session, packet);
    }

    public async Task BroadcastUserInOutAsync(UserSession session, InOutType type)
    {
        movementFanout.Discard(session);
        var result = BuildUserInOutPacket(session, type);
        if (logger.IsEnabled(LogLevel.Debug))
        {
            var nearby = sessionManager.Regions.GetNearbyUsers(session).ToList();
            logger.LogDebug(
                "INOUT broadcast: {Sender} (id={Id}) type={Type} → {Count} nearby [{Names}] in zone {Zone} region ({RX},{RZ})",
                session.Name, session.CharacterId, type, nearby.Count,
                string.Join(",", nearby.Select(u => u.Name)),
                session.ZoneId, session.RegionX, session.RegionZ);
        }

        if (interestPolicy.TracksVisibility)
        {
            var viewers = ViewersOf(session);
            if (type == InOutType.Out)
                HideCapped(session, viewers, result);
            else
                ShowCapped(session, viewers, AppearancePackets(session, result));
            return;
        }

        await sessionManager.Regions.SendToRegion(session, result);

        if (type != InOutType.Out && session.IsGM)
            await sessionManager.Regions.SendToRegion(session,
                AdminPanelPacketWriter.GmFx(session.CharacterId, session.GmModeEnabled));
        if (type != InOutType.Out && session.InCombatStance)
            await sessionManager.Regions.SendToRegion(session, BuildCombatStancePacket(session));
    }

    public Task ResendUserRecordAsync(UserSession session) =>
        sessionManager.Regions.SendToRegion(session, BuildUserInOutPacket(session, InOutType.In), excludeSender: false);

    public async Task BroadcastRegionTransitionAsync(UserSession session, int oldRegionX, int oldRegionZ)
    {
        var oldNearby = t_oldNearby ??= [];
        oldNearby.Clear();
        foreach (var user in sessionManager.Regions.GetNearbyUsersAt(
            session.Room, session.ZoneId, oldRegionX, oldRegionZ, session.CharacterId))
        {
            if (StealthSight.CanSee(user, session))
                oldNearby.Add(user);
        }

        var gainedSight = new List<UserSession>();
        foreach (var user in sessionManager.Regions.GetNearbyUsers(session))
        {
            if (StealthSight.CanSee(user, session) && !oldNearby.Remove(user))
                gainedSight.Add(user);
        }

        var lostSight = new List<UserSession>(oldNearby);
        oldNearby.Clear();

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug(
                "Region transition: {Name} ({OldRX},{OldRZ})→({NewRX},{NewRZ}) gainedSight=[{Gained}] lostSight=[{Lost}]",
                session.Name, oldRegionX, oldRegionZ, session.RegionX, session.RegionZ,
                string.Join(",", gainedSight.Select(u => u.Name)),
                string.Join(",", lostSight.Select(u => u.Name)));

        await ShowToAsync(session, gainedSight);
        await HideFromAsync(session, lostSight);
    }

    public async Task ShowToAsync(UserSession user, IReadOnlyCollection<UserSession> viewers)
    {
        if (viewers.Count == 0)
            return;

        var inPacket = BuildUserInOutPacket(user, InOutType.In);
        if (interestPolicy.TracksVisibility)
        {
            ShowCapped(user, viewers, AppearancePackets(user, inPacket));
            return;
        }

        await Task.WhenAll(viewers.Select(viewer => viewer.Client.SendPacket(inPacket)));
        if (user.IsGM)
        {
            var gmFx = AdminPanelPacketWriter.GmFx(user.CharacterId, user.GmModeEnabled);
            await Task.WhenAll(viewers.Select(viewer => viewer.Client.SendPacket(gmFx)));
        }
        if (user.InCombatStance)
        {
            var stance = BuildCombatStancePacket(user);
            await Task.WhenAll(viewers.Select(viewer => viewer.Client.SendPacket(stance)));
        }
    }

    public async Task HideFromAsync(UserSession user, IReadOnlyCollection<UserSession> viewers)
    {
        if (viewers.Count == 0)
            return;

        var outPacket = BuildUserInOutPacket(user, InOutType.Out);
        if (interestPolicy.TracksVisibility)
        {
            HideCapped(user, viewers, outPacket);
            return;
        }

        await Task.WhenAll(viewers.Select(viewer => viewer.Client.SendPacket(outPacket)));
    }

    public void RefreshVisiblePlayers(UserSession viewer, long pass)
    {
        ReconcileShown(viewer, VisibleUsersAround(viewer, Around()), change =>
        {
            SendRemoved(viewer, change);
            foreach (var user in change.Added)
                Enqueue(viewer, user.Interest.AppearanceFor(pass, (service: this, user), static state =>
                    AppearancePackets(state.user, state.service.BuildUserInOutPacket(state.user, InOutType.In))));
        });
    }

    private static void SendRemoved(UserSession viewer, VisibleChange change)
    {
        foreach (var characterId in change.Removed)
            _ = viewer.Client.SendPacket(VisibilityPacketWriter.UserOut(characterId));
    }

    private void ReconcileShown(UserSession viewer, List<UserSession> candidates, Action<VisibleChange> apply) =>
        viewer.Interest.Visible.Reconcile(
            shown => interestPolicy.SelectVisible(viewer, candidates, shown),
            interestPolicy.NextCapRefresh(viewer, interestPolicy.Now),
            apply);

    private void ShowCapped(UserSession user, IEnumerable<UserSession> viewers, IReadOnlyList<Packet> packets)
    {
        var now = interestPolicy.Now;
        foreach (var viewer in viewers)
        {
            viewer.Interest.Visible.Admit(
                user,
                interestPolicy.AlwaysShows(viewer, user, now),
                interestPolicy.CapFor(viewer),
                () => Enqueue(viewer, packets));
        }
    }

    private static void HideCapped(UserSession user, IEnumerable<UserSession> viewers, Packet outPacket)
    {
        foreach (var viewer in viewers)
            viewer.Interest.Visible.Forget(user.CharacterId, () => _ = viewer.Client.SendPacket(outPacket));
    }

    private async Task SendShownUsersAsync(UserSession viewer, List<UserSession> users)
    {
        if (!interestPolicy.TracksVisibility)
        {
            await SendUserSnapshotAsync(viewer, users);
            return;
        }

        viewer.Interest.Visible.Read(shown =>
            Enqueue(viewer, UserSnapshotPackets(viewer, [.. users.Where(user => shown(user.CharacterId))])));
    }

    private static void Enqueue(UserSession viewer, IReadOnlyList<Packet> packets)
    {
        for (var index = 0; index < packets.Count; index++)
            _ = viewer.Client.SendPacket(packets[index]);
    }

    private static List<Packet> AppearancePackets(UserSession user, Packet inPacket)
    {
        List<Packet> packets = [inPacket];
        if (user.IsGM)
            packets.Add(AdminPanelPacketWriter.GmFx(user.CharacterId, user.GmModeEnabled));
        if (user.InCombatStance)
            packets.Add(BuildCombatStancePacket(user));
        return packets;
    }

    private List<UserSession> ViewersOf(UserSession user)
    {
        var viewers = new List<UserSession>();
        foreach (var viewer in sessionManager.Regions.GetNearbyUsers(user))
        {
            if (StealthSight.CanSee(viewer, user))
                viewers.Add(viewer);
        }

        return viewers;
    }

    private List<UserSession> VisibleUsersAround(UserSession session) => VisibleUsersAround(session, []);

    private static List<UserSession> Around()
    {
        var around = t_around ??= [];
        around.Clear();
        return around;
    }

    private List<UserSession> VisibleUsersAround(UserSession session, List<UserSession> users)
    {
        var seen = t_seen ??= [];
        seen.Clear();
        foreach (var user in sessionManager.Regions.GetNearbyUsers(session))
        {
            if (StealthSight.CanSee(session, user) && seen.Add(user.CharacterId))
                users.Add(user);
        }

        return users;
    }

    private Packet BuildUserInOutPacket(UserSession session, InOutType type) =>
        UserInfoPacketWriter.InOut(
            (byte)type,
            session.CharacterId,
            type == InOutType.Out ? null : UserStateOf(session));


    private async Task SendUserSnapshotAsync(UserSession session, List<UserSession> users)
    {
        foreach (var packet in UserSnapshotPackets(session, users))
            await session.Client.SendPacket(packet);
    }

    private List<Packet> UserSnapshotPackets(UserSession session, List<UserSession> users)
    {
        var result = VisibilityPacketWriter.SnapshotHeader(
            GameOpcodes.GS_REQ_USERIN, (short)users.Count);
        foreach (var user in users)
        {
            VisibilityPacketWriter.BeginUserRecord(result, user.CharacterId);
            WriteUserInfo(result, user);
        }

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug(
                "REQ_USERIN response → {Recipient}: {Count} users [{Names}]",
                session.Name, users.Count, string.Join(",", users.Select(u => u.Name)));

        List<Packet> packets = [result.CompressIfNeeded()];
        foreach (var user in users)
        {
            if (user.InCombatStance)
                packets.Add(BuildCombatStancePacket(user));
            if (user.IsGM)
                packets.Add(AdminPanelPacketWriter.GmFx(user.CharacterId, user.GmModeEnabled));
        }

        if (StallsInView(users) is { } stalls)
            packets.Add(stalls);

        return packets;
    }

    private static Packet BuildCombatStancePacket(UserSession session)
    {
        return VisibilityPacketWriter.CombatStance(
            session.CharacterId,
            (byte)StateChangeType.CombatStance,
            (byte)(session.InCombatStance ? CombatStanceState.Ready : CombatStanceState.Relaxed));
    }

    private static async Task SendNpcSnapshotAsync(UserSession session, List<NpcInstance> npcs)
    {
        var result = VisibilityPacketWriter.SnapshotHeader(
            GameOpcodes.GS_REQ_NPCIN, (short)npcs.Count);
        foreach (var npc in npcs)
        {
            VisibilityPacketWriter.BeginNpcRecord(result, npc.UniqueId);
            NpcPacketMapper.WriteNpcInfo(result, npc);
        }

        await session.Client.SendPacket(result.CompressIfNeeded());
    }

    private void WriteUserInfo(Packet packet, UserSession session) =>
        UserInfoPacketWriter.WriteRecord(packet, UserStateOf(session));

    private UserInfoPacketWriter.UserState UserStateOf(UserSession session)
    {
        UserInfoPacketWriter.ClanState? clanState = null;
        if (session.KnightsId > 0)
        {
            var clan = sessionManager.Knights.GetClan(session.KnightsId);
            var alliance = sessionManager.Knights.GetAllianceForClan(session.KnightsId);
            clanState = new UserInfoPacketWriter.ClanState(
                (short)(alliance?.MainClanId ?? 0),
                session.KnightsName,
                clan?.Grade ?? 0,
                clan?.Ranking ?? 0,
                clan?.MarkVersion ?? 0,
                clan?.Cape ?? 0,
                clan?.CapeR ?? 0,
                clan?.CapeG ?? 0,
                clan?.CapeB ?? 0,
                clan?.Flag ?? 0);
        }

        var visuals = new List<UserInfoPacketWriter.VisualItem>(InventoryConstants.VisualSlotCount);
        foreach (var slot in InventoryConstants.VisualSlots)
        {
            var item = session.GetEquippedItem(slot);
            visuals.Add(new UserInfoPacketWriter.VisualItem(item.ItemId, item.Durability, item.Flag));
        }

        return new UserInfoPacketWriter.UserState(
            session.Name,
            (byte)session.Nation,
            session.KnightsId,
            session.KnightsFame,
            clanState,
            GetNoClanNationCode(session),
            session.Level,
            session.Race,
            session.Class,
            session.GetPosX,
            session.GetPosZ,
            session.GetPosY,
            session.Face,
            session.Hair,
            PoseOf(session),
            NeedParty: false,
            session.IsGM && session.GmModeEnabled,
            session.IsPartyLeader,
            (byte)session.Invisibility,
            session.Direction,
            session.ZoneId,
            session.IsHidingHelmet,
            session.DisplayTitleId,
            visuals,
            session.NationRanks);
    }

    private static byte PoseOf(UserSession session) => (byte)(
        session.Hp <= 0 ? UserPoseState.Dead
        : session.IsMining ? UserPoseState.Mining
        : session.IsFishing ? UserPoseState.Fishing
        : session.IsSitting ? UserPoseState.Sitting
        : UserPoseState.Standing);

    private static ushort GetNoClanNationCode(UserSession session)
    {
        // No-clan branch: king > GM > nation-war-zone > default-by-nation
        if (session.IsGM) return 99;
        return session.Nation switch
        {
            AccountNation.Karus => 93,
            AccountNation.ElMorad => 94,
            _ => 0,
        };
    }

    private static bool ShouldIncludeNpc(NpcInstance npc) =>
        npc.IsAlive || npc.NpcId == JuraidMountainService.BridgeNpcId || npc.GateOpen != 0 || npc.ObjectType != 0;
}
