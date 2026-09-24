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
        if (count < 0) return;
        SkillData.EnsureLoaded();
        var entries = new List<PlayStyles.Entry>(count);
        for (int i = 0; i < count; i++)
        {
            if (p.RemainingBytes < PlayStyles.LayoutFixedBytes) return;
            var entry = new PlayStyles.Entry(p.ReadInt(), (PlayStyles.Page)p.ReadByte(), p.ReadByte(), p.ReadByte(), p.ReadByte());
            int primaryType = p.ReadByte();
            int msp = p.ReadShort();
            int recast = p.ReadShort();
            int duration = p.ReadShort();
            int buffType = p.ReadByte();
            int speed = p.ReadShort();
            int iconId = p.ReadInt();
            int belowHpPct = p.ReadByte();
            string title = p.ReadString();
            string description = p.ReadString();
            SkillData.Get(entry.SkillId)?.ApplyServerValues(primaryType, msp, recast, duration, buffType, speed, iconId, belowHpPct, title, description);
            entries.Add(entry);
        }
        PlayStyles.ApplyLayout(entries);
        PlayStyleLayoutEvent?.Invoke();
    }

    private void HandlePlayStyleState(Packet p)
    {
        if (p.RemainingBytes < 2) return;
        int active = p.ReadByte();
        byte usable = p.ReadByte();
        bool changed = PlayStyles.ApplyState(active, usable);
        PlayStyleStateEvent?.Invoke(changed);
    }
}
