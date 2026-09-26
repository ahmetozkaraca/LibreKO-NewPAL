using System;
using System.Collections.Generic;

namespace LibreKO.Network;

public partial class Net
{
    public PlayStyles PlayStyles { get; } = new();
    public event Action? PlayStyleLayoutEvent;
    public event Action<bool>? PlayStyleStateEvent;
    public event Action<int, int>? OpeningEvent;
    public event Action<int>? RiposteEvent;
    public event Action<int>? CooldownResetEvent;
    public event Action<int, int, int, int, int, int>? SanctuaryEvent;
    public event Action<FieldCast>? FieldEvent;

    public readonly record struct FieldCast(
        int CasterId, int SkillId, int KoX, int KoZ, int Radius, int DelayTenths, int Seconds, bool Burns);

    private void HandlePlayStyle(Packet p)
    {
        if (p.RemainingBytes < 1) return;
        byte sub = p.ReadByte();
        if (sub == PlayStyles.LayoutSubOpcode)
            HandlePlayStyleLayout(p);
        else if (sub == PlayStyles.StateSubOpcode)
            HandlePlayStyleState(p);
        else if (sub == PlayStyles.OpeningSubOpcode && p.RemainingBytes >= 5)
            OpeningEvent?.Invoke(p.ReadInt(), p.ReadByte());
        else if (sub == PlayStyles.RiposteSubOpcode && p.RemainingBytes >= 1)
            RiposteEvent?.Invoke(p.ReadByte());
        else if (sub == PlayStyles.CooldownResetSubOpcode && p.RemainingBytes >= 4)
            CooldownResetEvent?.Invoke(p.ReadInt());
        else if (sub == PlayStyles.SanctuarySubOpcode && p.RemainingBytes >= PlayStyles.SanctuaryBytes)
            SanctuaryEvent?.Invoke(p.ReadInt(), p.ReadInt(), p.ReadShort(), p.ReadShort(), p.ReadByte(), p.ReadByte());
        else if (sub == PlayStyles.FieldSubOpcode && p.RemainingBytes >= PlayStyles.FieldBytes)
            FieldEvent?.Invoke(new FieldCast(
                p.ReadInt(), p.ReadInt(), p.ReadShort(), p.ReadShort(), p.ReadByte(), p.ReadByte(), p.ReadByte(), p.ReadByte() != 0));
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
            int skillId = p.ReadInt();
            var page = (PlayStyles.Page)p.ReadByte();
            int style = p.ReadByte();
            int requirement = p.ReadByte();
            var side = (PlayStyles.Side)p.ReadByte();
            var need = (PlayStyles.StanceNeed)p.ReadByte();
            int primaryType = p.ReadByte();
            int secondaryType = p.ReadByte();
            int castTime = p.ReadByte();
            int itemGroup = p.ReadByte();
            int msp = p.ReadShort();
            int recast = p.ReadShort();
            int duration = p.ReadShort();
            int buffType = p.ReadByte();
            int speed = p.ReadShort();
            int iconId = p.ReadInt();
            int cooldownKey = p.ReadInt();
            int range = p.ReadShort();
            int moral = p.ReadByte();
            int radius = p.ReadByte();
            int recoveryKey = p.ReadInt();
            int recovery = p.ReadShort();
            bool auto = p.ReadByte() != 0;
            string title = p.ReadString();
            string description = p.ReadString();
            SkillData.Get(skillId)?.ApplyServerValues(
                new SkillData.ServerValues(
                    primaryType, secondaryType, castTime, itemGroup, msp, recast, duration, buffType, speed, iconId, range, moral, radius),
                title, description);
            entries.Add(new PlayStyles.Entry(skillId, page, style, requirement, side, cooldownKey, need, recoveryKey, recovery, auto));
        }
        PlayStyles.ApplyLayout(entries);
        PlayStyleLayoutEvent?.Invoke();
    }

    private void HandlePlayStyleState(Packet p)
    {
        if (p.RemainingBytes < PlayStyles.StateBytes) return;
        int active = p.ReadByte();
        byte usable = p.ReadByte();
        var stance = (PlayStyles.Stance)p.ReadByte();
        bool changed = PlayStyles.ApplyState(active, usable, stance);
        PlayStyleStateEvent?.Invoke(changed);
    }
}
