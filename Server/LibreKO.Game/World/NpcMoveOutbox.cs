using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class NpcMoveOutbox
{
    private readonly Lock _sync = new();
    private readonly List<MoveBatchPacketWriter.NpcMove> _moves = [];
    private readonly Dictionary<int, int> _slots = [];

    public void Add(MoveBatchPacketWriter.NpcMove move)
    {
        using var scope = _sync.EnterScope();
        if (_slots.TryGetValue(move.UniqueId, out var slot))
        {
            _moves[slot] = move;
            return;
        }

        _slots[move.UniqueId] = _moves.Count;
        _moves.Add(move);
    }

    public void DrainTo(List<MoveBatchPacketWriter.NpcMove> into)
    {
        using var scope = _sync.EnterScope();
        into.AddRange(_moves);
        _moves.Clear();
        _slots.Clear();
    }
}
