using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class MovementFanout(SessionManager sessionManager, InterestPolicy policy)
{
    [ThreadStatic]
    private static ViewerBatch? t_batch;

    [ThreadStatic]
    private static List<UserSession>? t_observers;

    private readonly ConcurrentDictionary<int, NpcInstance> _deferredNpcs = new();
    private readonly Predicate<MoveBatchPacketWriter.NpcMove> _npcGone =
        move => sessionManager.Regions.GetNpc(move.UniqueId) is not { IsAlive: true };

    public void FlushPlayers()
    {
        if (!policy.TracksVisibility)
        {
            BroadcastPendingPlayers();
            return;
        }

        var now = policy.Now;
        var tiers = policy.MoveTiersAt(now);
        CatchUpNpcs(now);
        Parallel.ForEach(sessionManager.Snapshot(), viewer => FanOutTo(viewer, tiers, now));
    }

    public void Discard(UserSession mover)
    {
        var published = mover.Interest.Published;
        mover.Interest.Publish(published?.AsSettled() ?? new PublishedMove(PlayerMoveOf(mover), settled: true));
        if (!policy.TracksVisibility)
            return;

        var observers = t_observers ??= [];
        mover.Interest.Observers.CopyTo(observers);
        foreach (var viewer in observers)
            viewer.Interest.Visible.Barrier();
        observers.Clear();
    }

    public Task PublishNpcMoveAsync(NpcInstance npc, ushort moveRate)
    {
        var move = new MoveBatchPacketWriter.NpcMove(npc.UniqueId, npc.GetPosX, npc.GetPosZ, npc.GetPosY, moveRate);
        if (!policy.ShapesNpcMoves)
            return sessionManager.Regions.BroadcastFromNpc(npc, MoveBatchPacketWriter.Single(move));

        FanOut(npc, move, policy.Now);
        return Task.CompletedTask;
    }

    public void FlushOutboxes()
    {
        if (!policy.BatchesMovement)
            return;

        foreach (var viewer in sessionManager.Snapshot())
        {
            var batch = t_batch ??= new ViewerBatch();
            batch.Begin(this, viewer, batches: true);
            viewer.Interest.NpcOutbox.DrainTo(batch.Npcs);
            batch.Send();
        }
    }

    private void FanOutTo(UserSession viewer, MoveTiers tiers, long now)
    {
        if (!RegionManager.IsInWorld(viewer) || policy.Congested(viewer))
            return;

        var batch = t_batch ??= new ViewerBatch();
        batch.Begin(this, viewer, policy.BatchesMovement && viewer.Interest.AcceptsMoveBatch);
        viewer.Interest.Visible.Visit(new ViewerPass(tiers, batch, now), DeliverTo, SendBatch);
    }

    private static void DeliverTo(in ViewerPass pass, UserSession mover, ref MoveDelivery delivery)
    {
        var published = mover.Interest.Published;
        if (published == null || ReferenceEquals(published, delivery.Sent))
            return;

        var viewer = pass.Batch.Viewer;
        if (published.Settled || mover.Hp <= 0 || !StealthSight.CanSee(viewer, mover))
        {
            delivery.Sent = published;
            return;
        }

        if (!pass.Tiers.Claim(ref delivery.DueAt, viewer, mover, published.Stops, pass.Now))
            return;

        delivery.Sent = published;
        pass.Batch.Add(published);
    }

    private static void SendBatch(ViewerPass pass)
    {
        if (pass.Batch.Batches)
            pass.Batch.Viewer.Interest.NpcOutbox.DrainTo(pass.Batch.Npcs);
        pass.Batch.Send();
    }

    private readonly record struct ViewerPass(MoveTiers Tiers, ViewerBatch Batch, long Now);

    private void BroadcastPendingPlayers()
    {
        foreach (var session in sessionManager.Snapshot())
        {
            if (session.Interest.TakeUnbroadcast() is { } published)
                _ = sessionManager.Regions.SendToRegion(session, published.Single);
        }
    }

    private void FanOut(NpcInstance npc, MoveBatchPacketWriter.NpcMove? fresh, long now)
    {
        var fanout = npc.Fanout;
        using var scope = fanout.Enter();
        if (fresh is { } published)
            fanout.Publish(published);

        var move = fanout.Latest;
        var tiers = policy.TiersMovement;
        var intervals = policy.MoveTiersAt(now);
        var batches = policy.BatchesMovement;
        Packet? single = null;
        var deferred = false;
        foreach (var viewer in sessionManager.Regions.GetNearbyUsersForNpc(npc))
        {
            if (tiers)
            {
                var interval = intervals.IntervalFor(Reach.DistanceSquared(viewer.X, viewer.Z, npc.X, npc.Z));
                var claim = fanout.Claim(viewer.CharacterId, interval, now);
                if (claim == MoveClaim.NotDue && policy.IsFullRate(viewer, npc, now))
                    claim = fanout.Claim(viewer.CharacterId, InterestPolicy.EveryUpdate, now);

                deferred |= claim == MoveClaim.NotDue;
                if (claim != MoveClaim.Due)
                    continue;
            }

            if (batches && viewer.Interest.AcceptsMoveBatch)
                viewer.Interest.NpcOutbox.Add(move);
            else
                _ = viewer.Client.SendPacket(single ??= MoveBatchPacketWriter.Single(move));
        }

        fanout.Prune(now, policy.DeliveryMemory);
        if (deferred)
            _deferredNpcs[npc.UniqueId] = npc;
        else
            _deferredNpcs.TryRemove(new KeyValuePair<int, NpcInstance>(npc.UniqueId, npc));
    }

    private void CatchUpNpcs(long now)
    {
        if (_deferredNpcs.IsEmpty)
            return;

        Parallel.ForEach(_deferredNpcs, entry =>
        {
            var npc = entry.Value;
            if (npc.IsAlive && ReferenceEquals(sessionManager.Regions.GetNpc(npc.UniqueId), npc))
            {
                FanOut(npc, fresh: null, now);
                return;
            }

            _deferredNpcs.TryRemove(entry);
        });
    }

    private static MoveBatchPacketWriter.PlayerMove PlayerMoveOf(UserSession session) => new(
        session.CharacterId, session.MoveOldWillX, session.MoveOldWillZ,
        session.MoveOldWillY, session.MoveOldSpeed, session.MoveOldEcho);

    private sealed class ViewerBatch
    {
        private readonly List<PublishedMove> _players = [];
        private readonly List<byte[]> _records = [];
        private MovementFanout _owner = null!;

        public UserSession Viewer { get; private set; } = null!;

        public bool Batches { get; private set; }

        public List<MoveBatchPacketWriter.NpcMove> Npcs { get; } = [];

        public void Begin(MovementFanout owner, UserSession viewer, bool batches)
        {
            _owner = owner;
            Viewer = viewer;
            Batches = batches;
            _players.Clear();
            Npcs.Clear();
        }

        public void Add(PublishedMove move)
        {
            if (Batches)
                _players.Add(move);
            else
                _ = Viewer.Client.SendPacket(move.Single);
        }

        public void Send()
        {
            Npcs.RemoveAll(_owner._npcGone);
            if (_players.Count + Npcs.Count == 1)
            {
                _ = Viewer.Client.SendPacket(_players.Count == 1
                    ? _players[0].Single
                    : MoveBatchPacketWriter.Single(Npcs[0]));
            }
            else if (_players.Count + Npcs.Count > 1)
                SendChunks();

            _players.Clear();
            Npcs.Clear();
            Viewer = null!;
            _owner = null!;
        }

        private void SendChunks()
        {
            _records.Clear();
            foreach (var move in _players)
                _records.Add(move.Record);

            var players = CollectionsMarshal.AsSpan(_records);
            var npcs = CollectionsMarshal.AsSpan(Npcs);
            while (!players.IsEmpty || !npcs.IsEmpty)
            {
                var playerChunk = players[..Math.Min(players.Length, MoveBatchPacketWriter.MaxMovesPerKind)];
                var npcChunk = npcs[..Math.Min(npcs.Length, MoveBatchPacketWriter.MaxMovesPerKind)];
                _ = Viewer.Client.SendPacket(MoveBatchPacketWriter.Batch(playerChunk, npcChunk));
                players = players[playerChunk.Length..];
                npcs = npcs[npcChunk.Length..];
            }

            _records.Clear();
        }
    }
}
