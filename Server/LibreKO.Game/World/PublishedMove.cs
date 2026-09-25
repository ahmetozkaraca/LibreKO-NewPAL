using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public sealed class PublishedMove(MoveBatchPacketWriter.PlayerMove move, bool settled)
{
    private Packet? _single;
    private byte[]? _record;

    public MoveBatchPacketWriter.PlayerMove Move { get; } = move;

    public bool Settled { get; } = settled;

    public bool Stops => Move.Echo == WorldMovementService.MoveEchoFinish;

    public Packet Single
    {
        get
        {
            var single = Volatile.Read(ref _single);
            if (single != null)
                return single;

            single = MoveBatchPacketWriter.Single(Move);
            return Interlocked.CompareExchange(ref _single, single, null) ?? single;
        }
    }

    public byte[] Record
    {
        get
        {
            var record = Volatile.Read(ref _record);
            if (record != null)
                return record;

            record = MoveBatchPacketWriter.Record(Move);
            return Interlocked.CompareExchange(ref _record, record, null) ?? record;
        }
    }

    public PublishedMove AsSettled() => Settled ? this : new PublishedMove(Move, settled: true);
}
