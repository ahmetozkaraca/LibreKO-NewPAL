using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class MovementFanout(SessionManager sessionManager, InterestPolicy policy)
{
    private readonly ConcurrentDictionary<int, NpcInstance> _deferredNpcs = new();
    private readonly Predicate<MoveBatchPacketWriter.PlayerMove> _playerGone =
        move => sessionManager.GetByCharacterId(move.CharacterId) is not { Hp: > 0 };
    private readonly Predicate<MoveBatchPacketWriter.NpcMove> _npcGone =
        move => sessionManager.Regions.GetNpc(move.UniqueId) is not { IsAlive: true };

    public void FlushPlayers()
    {
        if (!policy.ShapesPlayerMoves)
        {
            BroadcastPendingPlayers();
            return;
        }

        var now = policy.Now;
        if (policy.CapsPlayers)
        {
            FlushToViewers(now);
            return;
        }

        var singles = new SingleMoves();
        foreach (var mover in sessionManager.GetAll())
        {
            if (mover.MovePending || mover.Interest.Fanout.Deferred)
                FanOut(mover, now, singles);
        }

        CatchUpNpcs(now);
        FlushOutboxes(singles);
    }

    public void Discard(UserSession mover)
    {
        var fanout = mover.Interest.Fanout;
        using var scope = fanout.Enter();
        mover.MovePending = false;
        fanout.Settle();
        mover.Interest.Publish(new PublishedMove(PlayerMoveOf(mover), settled: true));
        if (!policy.BatchesMovement)
            return;

        foreach (var viewer in sessionManager.Regions.GetNearbyUsers(mover))
            viewer.Interest.Outbox.Discard(mover.CharacterId);
    }

    public Task PublishNpcMoveAsync(NpcInstance npc, ushort moveRate)
    {
        var move = new MoveBatchPacketWriter.NpcMove(npc.UniqueId, npc.GetPosX, npc.GetPosZ, npc.GetPosY, moveRate);
        if (!policy.ShapesNpcMoves)
            return sessionManager.Regions.BroadcastFromNpc(npc, MoveBatchPacketWriter.Single(move));

        FanOut(npc, move, policy.Now);
        return Task.CompletedTask;
    }

    public void FlushOutboxes() => FlushOutboxes(new SingleMoves());

    private void FlushOutboxes(SingleMoves singles)
    {
        if (!policy.BatchesMovement)
            return;

        foreach (var viewer in sessionManager.GetAll())
            viewer.Interest.Outbox.Flush((fanout: this, viewer, singles), static (state, players, npcs) =>
                state.fanout.SendBatch(state.viewer, players, npcs, state.singles));
    }

    private void FlushToViewers(long now)
    {
        var viewers = sessionManager.Snapshot();
        foreach (var mover in viewers)
            PublishPending(mover);

        CatchUpNpcs(now);
        Parallel.ForEach(viewers, viewer => FanOutTo(viewer, now));
    }

    private static void PublishPending(UserSession mover)
    {
        if (!mover.MovePending)
            return;

        using var scope = mover.Interest.Fanout.Enter();
        if (!mover.MovePending)
            return;

        mover.MovePending = false;
        if (mover.Hp > 0)
            mover.Interest.Publish(new PublishedMove(PlayerMoveOf(mover), settled: false));
    }

    private void FanOutTo(UserSession viewer, long now)
    {
        if (!RegionManager.IsInWorld(viewer) || policy.Congested(viewer))
            return;

        var batches = policy.BatchesMovement && viewer.Interest.AcceptsMoveBatch;
        viewer.Interest.Visible.Visit(new ViewerPass(policy, viewer, now, batches), DeliverTo);
        if (batches)
            viewer.Interest.Outbox.Flush((fanout: this, viewer), static (state, players, npcs) =>
                state.fanout.SendBatch(state.viewer, players, npcs, singles: null));
    }

    private static void DeliverTo(in ViewerPass pass, UserSession mover, ref MoveDelivery delivery)
    {
        var published = mover.Interest.Published;
        if (published == null || ReferenceEquals(published, delivery.Sent))
            return;

        var viewer = pass.Viewer;
        if (published.Settled || mover.Hp <= 0 || !StealthSight.CanSee(viewer, mover))
        {
            delivery.Sent = published;
            return;
        }

        var policy = pass.Policy;
        var interval = published.Stops || !policy.TiersMovement
            ? InterestPolicy.EveryUpdate
            : policy.IntervalFor(viewer, mover, pass.Now);
        if (!InterestPolicy.TryClaim(ref delivery.DueAt, interval, pass.Now))
            return;

        delivery.Sent = published;
        if (pass.Batches)
            viewer.Interest.Outbox.Add(published.Move);
        else
            _ = viewer.Client.SendPacket(published.Single);
    }

    private readonly record struct ViewerPass(InterestPolicy Policy, UserSession Viewer, long Now, bool Batches);

    private void BroadcastPendingPlayers()
    {
        foreach (var session in sessionManager.GetAll())
        {
            if (!session.MovePending)
                continue;
            session.MovePending = false;

            _ = sessionManager.Regions.SendToRegion(session, MoveBatchPacketWriter.Single(PlayerMoveOf(session)));
        }
    }

    private void FanOut(UserSession mover, long now, SingleMoves singles)
    {
        var fanout = mover.Interest.Fanout;
        using var scope = fanout.Enter();
        var fresh = mover.MovePending;
        if (fresh)
            mover.MovePending = false;

        if (mover.Hp <= 0 || (!fresh && !fanout.Deferred))
        {
            fanout.Conclude(deferred: false, now, policy.DeliveryMemory);
            return;
        }

        if (fresh)
            fanout.Publish(PlayerMoveOf(mover));

        var move = fanout.Latest;
        var stops = move.Echo == WorldMovementService.MoveEchoFinish;
        var tiers = policy.TiersMovement;
        var caps = policy.CapsPlayers;
        var batches = policy.BatchesMovement;
        Packet? single = null;
        var deferred = false;
        foreach (var viewer in sessionManager.Regions.GetNearbyUsers(mover))
        {
            if (!StealthSight.CanSee(viewer, mover)
                || (caps && !viewer.Interest.Visible.Contains(mover.CharacterId)))
                continue;

            if (tiers)
            {
                var interval = stops
                    ? InterestPolicy.EveryUpdate
                    : policy.IntervalFor(viewer, mover, now);
                var claim = fanout.Claim(viewer.CharacterId, interval, now);
                deferred |= claim == MoveClaim.NotDue;
                if (claim != MoveClaim.Due)
                    continue;
            }

            if (batches && viewer.Interest.AcceptsMoveBatch)
                viewer.Interest.Outbox.Add(move);
            else
                _ = viewer.Client.SendPacket(single ??= singles.For(move));
        }

        fanout.Conclude(deferred, now, policy.DeliveryMemory);
    }

    private void FanOut(NpcInstance npc, MoveBatchPacketWriter.NpcMove? fresh, long now)
    {
        var fanout = npc.Fanout;
        using var scope = fanout.Enter();
        if (fresh is { } published)
            fanout.Publish(published);

        var move = fanout.Latest;
        var tiers = policy.TiersMovement;
        var batches = policy.BatchesMovement;
        Packet? single = null;
        var deferred = false;
        foreach (var viewer in sessionManager.Regions.GetNearbyUsersForNpc(npc))
        {
            if (tiers)
            {
                var interval = policy.IntervalFor(
                    Reach.DistanceSquared(viewer.X, viewer.Z, npc.X, npc.Z),
                    policy.IsFullRate(viewer, npc, now));
                var claim = fanout.Claim(viewer.CharacterId, interval, now);
                deferred |= claim == MoveClaim.NotDue;
                if (claim != MoveClaim.Due)
                    continue;
            }

            if (batches && viewer.Interest.AcceptsMoveBatch)
                viewer.Interest.Outbox.Add(move);
            else
                _ = viewer.Client.SendPacket(single ??= MoveBatchPacketWriter.Single(move));
        }

        fanout.Conclude(deferred, now, policy.DeliveryMemory);
        if (deferred)
            _deferredNpcs[npc.UniqueId] = npc;
        else
            _deferredNpcs.TryRemove(new KeyValuePair<int, NpcInstance>(npc.UniqueId, npc));
    }

    private void CatchUpNpcs(long now)
    {
        foreach (var npc in _deferredNpcs.Values)
        {
            if (npc.IsAlive && ReferenceEquals(sessionManager.Regions.GetNpc(npc.UniqueId), npc))
            {
                FanOut(npc, fresh: null, now);
                continue;
            }

            npc.Fanout.Settle();
            _deferredNpcs.TryRemove(new KeyValuePair<int, NpcInstance>(npc.UniqueId, npc));
        }
    }

    private static MoveBatchPacketWriter.PlayerMove PlayerMoveOf(UserSession session) => new(
        session.CharacterId, session.MoveOldWillX, session.MoveOldWillZ,
        session.MoveOldWillY, session.MoveOldSpeed, session.MoveOldEcho);

    private void SendBatch(
        UserSession viewer,
        List<MoveBatchPacketWriter.PlayerMove> players,
        List<MoveBatchPacketWriter.NpcMove> npcs,
        SingleMoves? singles)
    {
        players.RemoveAll(_playerGone);
        npcs.RemoveAll(_npcGone);
        if (players.Count + npcs.Count == 1)
        {
            _ = viewer.Client.SendPacket(players.Count == 1
                ? singles?.For(players[0]) ?? MoveBatchPacketWriter.Single(players[0])
                : singles?.For(npcs[0]) ?? MoveBatchPacketWriter.Single(npcs[0]));
            return;
        }

        var playerMoves = CollectionsMarshal.AsSpan(players);
        var npcMoves = CollectionsMarshal.AsSpan(npcs);
        while (!playerMoves.IsEmpty || !npcMoves.IsEmpty)
        {
            var playerChunk = playerMoves[..Math.Min(playerMoves.Length, MoveBatchPacketWriter.MaxMovesPerKind)];
            var npcChunk = npcMoves[..Math.Min(npcMoves.Length, MoveBatchPacketWriter.MaxMovesPerKind)];
            _ = viewer.Client.SendPacket(MoveBatchPacketWriter.Batch(playerChunk, npcChunk));
            playerMoves = playerMoves[playerChunk.Length..];
            npcMoves = npcMoves[npcChunk.Length..];
        }
    }

    private sealed class SingleMoves
    {
        private readonly Dictionary<MoveBatchPacketWriter.PlayerMove, Packet> _players = [];
        private readonly Dictionary<MoveBatchPacketWriter.NpcMove, Packet> _npcs = [];

        public Packet For(MoveBatchPacketWriter.PlayerMove move)
        {
            if (!_players.TryGetValue(move, out var packet))
                _players[move] = packet = MoveBatchPacketWriter.Single(move);
            return packet;
        }

        public Packet For(MoveBatchPacketWriter.NpcMove move)
        {
            if (!_npcs.TryGetValue(move, out var packet))
                _npcs[move] = packet = MoveBatchPacketWriter.Single(move);
            return packet;
        }
    }
}
