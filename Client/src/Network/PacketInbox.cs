using System;

namespace LibreKO.Network;

public sealed class PacketInbox
{
    private readonly PacketScheduler<Packet> _scheduler = new();
    private readonly MoveCoalescer<EntityMove> _moves = new();
    private readonly Action<Packet> _handle;
    private readonly Action<int, EntityMove> _apply;
    private readonly Action<Packet> _handleQueued;
    private readonly Func<Packet, FrameBudget, bool> _movesSettled;
    private readonly Func<long> _clock;
    private readonly long _budget;
    private readonly long _catchUpAge;

    public PacketInbox(Action<Packet> handle, Action<int, EntityMove> apply, Func<long> clock,
        long budget, long catchUpAge)
    {
        _handle = handle;
        _apply = apply;
        _handleQueued = HandleQueued;
        _movesSettled = MovesSettled;
        _clock = clock;
        _budget = budget;
        _catchUpAge = catchUpAge;
    }

    public void Enqueue(Packet packet, int selfId) =>
        _scheduler.Enqueue(packet, PacketTriage.Lane(packet, selfId), _clock());

    public void Drain()
    {
        var budget = new FrameBudget(_clock, _budget, _catchUpAge);
        _scheduler.Drain(_handleQueued, budget, _movesSettled);
        _moves.Drain(_apply, budget);
    }

    public void Move(int id, EntityMove move) => _moves.Add(id, move, _clock());

    public void Flush(int id) => _moves.Flush(id, _apply);

    public void ForgetMoves() => _moves.Clear();

    public void Clear()
    {
        _scheduler.Clear(static packet => packet.Release());
        _moves.Clear();
    }

    private bool MovesSettled(Packet packet, FrameBudget budget)
    {
        if (PacketTriage.KeepsMoveOrder((GameOpcodes)packet.GetOpcode())) return true;
        _moves.Drain(_apply, budget);
        return _moves.IsEmpty;
    }

    private void HandleQueued(Packet packet)
    {
        try
        {
            if (!PacketTriage.KeepsMoveOrder((GameOpcodes)packet.GetOpcode()))
                _moves.FlushAll(_apply);
            _handle(packet);
        }
        finally
        {
            packet.Release();
        }
    }
}
