using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class MoveOutbox
{
    private readonly Lock _sync = new();
    private readonly List<MoveBatchPacketWriter.PlayerMove> _players = [];
    private readonly List<MoveBatchPacketWriter.NpcMove> _npcs = [];

    public void Add(MoveBatchPacketWriter.PlayerMove move)
    {
        using var scope = _sync.EnterScope();
        _players.Add(move);
    }

    public void Add(MoveBatchPacketWriter.NpcMove move)
    {
        using var scope = _sync.EnterScope();
        _npcs.Add(move);
    }

    public void Discard(int characterId)
    {
        using var scope = _sync.EnterScope();
        for (var index = _players.Count - 1; index >= 0; index--)
        {
            if (_players[index].CharacterId == characterId)
                _players.RemoveAt(index);
        }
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
    }
}
