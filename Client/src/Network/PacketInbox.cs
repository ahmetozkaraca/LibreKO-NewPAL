using System;

namespace LibreKO.Network;

public sealed class PacketInbox
{
    private readonly PacketScheduler<Packet> _scheduler = new();
    private readonly MoveCoalescer<EntityMove> _moves = new();
    private readonly Action<Packet> _handle;
    private readonly Action<int, EntityMove> _apply;
    private readonly Action<Packet> _handleQueued;
    private readonly Func<long> _clock;
    private readonly long _budget;
    private readonly long _maxDeferral;

    public PacketInbox(Action<Packet> handle, Action<int, EntityMove> apply, Func<long> clock,
        long budget, long maxDeferral)
    {
        _handle = handle;
        _apply = apply;
        _handleQueued = HandleQueued;
        _clock = clock;
        _budget = budget;
        _maxDeferral = maxDeferral;
    }

    public void Enqueue(Packet packet, int selfId) =>
        _scheduler.Enqueue(packet, PacketTriage.Lane(packet, selfId), _clock());

    public void Drain()
    {
        var budget = new FrameBudget(_clock, _budget, _maxDeferral);
        _scheduler.Drain(_handleQueued, budget);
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
