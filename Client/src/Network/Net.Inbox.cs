using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace LibreKO.Network;

public partial class Net
{
    private const double PacketBudgetMs = 2.5;
    private const double PacketMaxDeferralMs = 250.0;
    private const double MillisecondsPerSecond = 1000.0;

    private static readonly long PacketBudgetTicks = ToTicks(PacketBudgetMs);
    private static readonly long PacketMaxDeferralTicks = ToTicks(PacketMaxDeferralMs);

    private readonly HashSet<int> _deadNpcs = new();
    private PacketInbox? _inboxInstance;
    private Action<int, float, float, float, float, bool>? _entityMoved;

    public event Action<int, float, float, float, float, bool>? EntityMoveEvent
    {
        add => _entityMoved += value;
        remove => _entityMoved -= value;
    }

    private PacketInbox Inbox => _inboxInstance ??= new PacketInbox(
        HandleSafely, ApplyMove, Stopwatch.GetTimestamp, PacketBudgetTicks, PacketMaxDeferralTicks);

    private static long ToTicks(double milliseconds) =>
        (long)(milliseconds * Stopwatch.Frequency / MillisecondsPerSecond);

    private void DrainInbox()
    {
        while (_conn.Incoming.TryDequeue(out var p))
            Inbox.Enqueue(p, MyCharId);
        Inbox.Drain();
    }

    private void HandleSafely(Packet p)
    {
        try { Handle(p); }
        catch (Exception e) { Diag.Report($"packet 0x{p.GetOpcode():X2}", e); }
    }

    private void RaiseMove(int id, float x, float z, float y, float speed, bool travelling) =>
        Inbox.Move(id, new EntityMove(x, z, y, speed, travelling));

    private void FlushMove(int id) => Inbox.Flush(id);

    private void ApplyMove(int id, EntityMove move)
    {
        if (_known.TryGetValue(id, out var known))
        {
            known.X = move.X;
            known.Z = move.Z;
            known.Y = move.Y;
            known.Dead = false;
        }
        try { _entityMoved?.Invoke(id, move.X, move.Z, move.Y, move.Speed, move.Travelling); }
        catch (Exception e) { Diag.Report($"move {id}", e); }
    }

    private void ResetInbox() => Inbox.Clear();

    public void ForgetCorpse(int id)
    {
        _known.Remove(id);
        _deadNpcs.Remove(id);
    }

    private void ForgetKnownEntities()
    {
        Inbox.ForgetMoves();
        _known.Clear();
        _deadNpcs.Clear();
    }
}
