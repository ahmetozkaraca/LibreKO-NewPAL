using System;
using System.IO;

namespace LibreKO.Network;

public static class MoveBatchReader
{
    private const int CountBytes = sizeof(short);

    public static void ForEachEntry(Packet batch, int entryBytes, Action<Packet> read)
    {
        if (batch.RemainingBytes < CountBytes) return;
        int count = batch.ReadShort();
        for (int i = 0; i < count && batch.RemainingBytes >= entryBytes; i++)
        {
            int end = batch.RemainingBytes - entryBytes;
            read(batch);
            if (batch.RemainingBytes != end)
                throw new InvalidDataException(
                    $"Move batch entry {i} read {end + entryBytes - batch.RemainingBytes} bytes instead of {entryBytes}");
        }
    }
}
