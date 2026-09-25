using System.Diagnostics;

namespace LibreKO.Network;

public partial class Net
{
    private const byte ClientSettingsSubCapabilities = 4;
    private const byte ClientSettingsSubVisibleCap = 5;
    private const double VisibleCapAnnounceMs = 1000.0;

    private readonly VisibleCapAnnouncer _visibleCap =
        new(Stopwatch.GetTimestamp, ToTicks(VisibleCapAnnounceMs));

    private void HandleMoveBatch(Packet p)
    {
        if (p.Decoded is MoveBatchFrame frame)
        {
            for (int i = 0; i < frame.Count; i++)
                RaiseMove(frame.IdAt(i), frame.MoveAt(i));
            return;
        }

        MoveBatchReader.ForEachEntry(p, MoveWire.PlayerEntryBytes, HandleMove);
        MoveBatchReader.ForEachEntry(p, MoveWire.NpcEntryBytes, HandleNpcMove);
    }

    public void SendClientCapabilities()
    {
        var p = new Packet(GameOpcodes.GS_CLIENT_SETTINGS);
        p.WriteByte(ClientSettingsSubCapabilities);
        p.WriteUInt((uint)(ClientCapabilities.MoveBatch | ClientCapabilities.EffectBatch));
        _conn.Send(p);
        _visibleCap.Restart();
        AnnounceVisibleCap();
    }

    private void OnCrowdSettingsChanged() => _visibleCap.Want(CrowdSettings.MaxVisiblePlayers);

    private void AnnounceVisibleCap()
    {
        if (MyCharId == 0 || !_conn.Connected || !_visibleCap.TryTake(out int cap)) return;

        var p = new Packet(GameOpcodes.GS_CLIENT_SETTINGS);
        p.WriteByte(ClientSettingsSubVisibleCap);
        p.WriteUShort((ushort)cap);
        _conn.Send(p);
    }
}
