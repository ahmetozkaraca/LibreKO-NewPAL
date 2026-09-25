using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class MoveOutbox
{
    private readonly Lock _sync = new();
    private readonly List<MoveBatchPacketWriter.PlayerMove> _players = [];
    private readonly List<MoveBatchPacketWriter.NpcMove> _npcs = [];
    private readonly Dictionary<int, int> _playerSlots = [];
    private readonly Dictionary<int, int> _npcSlots = [];

    public void Add(MoveBatchPacketWriter.PlayerMove move)
    {
        using var scope = _sync.EnterScope();
        Collapse(_players, _playerSlots, move.CharacterId, move);
    }

    public void Add(MoveBatchPacketWriter.NpcMove move)
    {
        using var scope = _sync.EnterScope();
        Collapse(_npcs, _npcSlots, move.UniqueId, move);
    }

    public void Discard(int characterId)
    {
        using var scope = _sync.EnterScope();
        if (!_playerSlots.Remove(characterId, out var slot))
            return;

        _players.RemoveAt(slot);
        for (var index = slot; index < _players.Count; index++)
            _playerSlots[_players[index].CharacterId] = index;
    }

    public void Flush<TState>(
        TState state,
        Action<TState, List<MoveBatchPacketWriter.PlayerMove>, List<MoveBatchPacketWriter.NpcMove>> send)
    {
        using var scope = _sync.EnterScope();
        if (_players.Count == 0 && _npcs.Count == 0)
            return;

        send(state, _players, _npcs);
        _players.Clear();
        _npcs.Clear();
        _playerSlots.Clear();
        _npcSlots.Clear();
    }

    private static void Collapse<TMove>(List<TMove> moves, Dictionary<int, int> slots, int id, TMove move)
    {
        if (slots.TryGetValue(id, out var slot))
        {
            moves[slot] = move;
            return;
        }

        slots[id] = moves.Count;
        moves.Add(move);
    }
}
