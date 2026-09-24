using System;
using System.Collections.Generic;

namespace LibreKO.Network;

public partial class Net
{
    public PlayStyles PlayStyles { get; } = new();
    public event Action? PlayStyleLayoutEvent;
    public event Action<bool>? PlayStyleStateEvent;

    private void HandlePlayStyle(Packet p)
    {
        if (p.RemainingBytes < 1) return;
        byte sub = p.ReadByte();
        if (sub == PlayStyles.LayoutSubOpcode)
            HandlePlayStyleLayout(p);
        else if (sub == PlayStyles.StateSubOpcode)
            HandlePlayStyleState(p);
    }

    private void HandlePlayStyleLayout(Packet p)
    {
        if (p.RemainingBytes < 2) return;
        int count = p.ReadShort();
        if (count < 0 || p.RemainingBytes < count * PlayStyles.LayoutEntryBytes) return;
        var entries = new List<PlayStyles.Entry>(count);
        for (int i = 0; i < count; i++)
            entries.Add(new PlayStyles.Entry(p.ReadInt(), (PlayStyles.Page)p.ReadByte(), p.ReadByte(), p.ReadByte()));
        PlayStyles.ApplyLayout(entries);
        PlayStyleLayoutEvent?.Invoke();
    }

    private void HandlePlayStyleState(Packet p)
    {
        if (p.RemainingBytes < 2) return;
        int active = p.ReadByte();
        int count = p.ReadByte();
        if (p.RemainingBytes < count * PlayStyles.StateEntryBytes) return;
        var styles = new List<PlayStyles.Progress>(count);
        for (int i = 0; i < count; i++)
            styles.Add(new PlayStyles.Progress(p.ReadByte(), p.ReadByte(), p.ReadLong(), p.ReadLong()));
        bool changed = PlayStyles.ApplyState(active, styles);
        PlayStyleStateEvent?.Invoke(changed);
    }
}
