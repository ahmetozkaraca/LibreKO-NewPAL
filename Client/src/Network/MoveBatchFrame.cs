using System;
using System.Collections.Concurrent;

namespace LibreKO.Network;

public interface IDecodedPacket
{
    void Release();
}

public sealed class MoveBatchFrame : IDecodedPacket
{
    private const int InitialCapacity = 64;

    private static readonly ConcurrentQueue<MoveBatchFrame> Pool = new();

    private readonly Action<Packet> _readPlayer;
    private readonly Action<Packet> _readNpc;
    private int[] _ids = new int[InitialCapacity];
    private EntityMove[] _moves = new EntityMove[InitialCapacity];

    private MoveBatchFrame()
    {
        _readPlayer = p => Add(MoveWire.ReadPlayer(p, out int id), id);
        _readNpc = p => Add(MoveWire.ReadNpc(p, out int id), id);
    }

    public int Count { get; private set; }

    public int IdAt(int index) => _ids[index];

    public EntityMove MoveAt(int index) => _moves[index];

    public static MoveBatchFrame Decode(Packet batch)
    {
        var frame = Pool.TryDequeue(out var pooled) ? pooled : new MoveBatchFrame();
        MoveBatchReader.ForEachEntry(batch, MoveWire.PlayerEntryBytes, frame._readPlayer);
        MoveBatchReader.ForEachEntry(batch, MoveWire.NpcEntryBytes, frame._readNpc);
        return frame;
    }

    public void Release()
    {
        Count = 0;
        Pool.Enqueue(this);
    }

    private void Add(EntityMove move, int id)
    {
        if (Count == _ids.Length)
        {
            Array.Resize(ref _ids, Count * 2);
            Array.Resize(ref _moves, Count * 2);
        }

        _ids[Count] = id;
        _moves[Count] = move;
        Count++;
    }
}
