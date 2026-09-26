using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.Protocol.Writers;

public static class PlayStylePacketWriter
{
    public readonly record struct LayoutEntry(
        int SkillId,
        byte Page,
        byte Style,
        byte Requirement,
        byte Side,
        byte Stance,
        byte PrimaryType,
        byte SecondaryType,
        byte CastTime,
        byte ItemGroup,
        short Msp,
        short Cooldown,
        short Duration,
        byte BuffType,
        short Speed,
        int IconId,
        int CooldownKey,
        short Range,
        byte Moral,
        byte Radius,
        int RecoveryKey,
        short Recovery,
        bool Auto,
        string Title,
        string Description);

    public static Packet Layout(IReadOnlyList<LayoutEntry> entries)
    {
        var packet = new Packet(GameOpcodes.GS_PLAY_STYLE);
        packet.WriteByte((byte)PlayStyleSubOpcode.Layout);
        packet.WriteShort((short)entries.Count);
        foreach (var entry in entries)
        {
            packet.WriteInt(entry.SkillId);
            packet.WriteByte(entry.Page);
            packet.WriteByte(entry.Style);
            packet.WriteByte(entry.Requirement);
            packet.WriteByte(entry.Side);
            packet.WriteByte(entry.Stance);
            packet.WriteByte(entry.PrimaryType);
            packet.WriteByte(entry.SecondaryType);
            packet.WriteByte(entry.CastTime);
            packet.WriteByte(entry.ItemGroup);
            packet.WriteShort(entry.Msp);
            packet.WriteShort(entry.Cooldown);
            packet.WriteShort(entry.Duration);
            packet.WriteByte(entry.BuffType);
            packet.WriteShort(entry.Speed);
            packet.WriteInt(entry.IconId);
            packet.WriteInt(entry.CooldownKey);
            packet.WriteShort(entry.Range);
            packet.WriteByte(entry.Moral);
            packet.WriteByte(entry.Radius);
            packet.WriteInt(entry.RecoveryKey);
            packet.WriteShort(entry.Recovery);
            packet.WriteByte(entry.Auto ? (byte)1 : (byte)0);
            packet.WriteString(entry.Title);
            packet.WriteString(entry.Description);
        }

        return packet;
    }

    public static Packet State(byte activeStyle, byte usableStyles, byte stance)
    {
        var packet = new Packet(GameOpcodes.GS_PLAY_STYLE);
        packet.WriteByte((byte)PlayStyleSubOpcode.State);
        packet.WriteByte(activeStyle);
        packet.WriteByte(usableStyles);
        packet.WriteByte(stance);
        return packet;
    }

    public static Packet Opening(int targetId, byte conditions)
    {
        var packet = new Packet(GameOpcodes.GS_PLAY_STYLE);
        packet.WriteByte((byte)PlayStyleSubOpcode.Opening);
        packet.WriteInt(targetId);
        packet.WriteByte(conditions);
        return packet;
    }

    public static Packet Riposte(byte seconds)
    {
        var packet = new Packet(GameOpcodes.GS_PLAY_STYLE);
        packet.WriteByte((byte)PlayStyleSubOpcode.Riposte);
        packet.WriteByte(seconds);
        return packet;
    }

    public static Packet Sanctuary(int casterId, int skillId, short x, short z, byte radius, byte seconds)
    {
        var packet = new Packet(GameOpcodes.GS_PLAY_STYLE);
        packet.WriteByte((byte)PlayStyleSubOpcode.Sanctuary);
        packet.WriteInt(casterId);
        packet.WriteInt(skillId);
        packet.WriteShort(x);
        packet.WriteShort(z);
        packet.WriteByte(radius);
        packet.WriteByte(seconds);
        return packet;
    }

    public static Packet Field(
        int casterId, int skillId, short x, short z, byte radius, byte delayTenths, byte seconds, bool burns)
    {
        var packet = new Packet(GameOpcodes.GS_PLAY_STYLE);
        packet.WriteByte((byte)PlayStyleSubOpcode.Field);
        packet.WriteInt(casterId);
        packet.WriteInt(skillId);
        packet.WriteShort(x);
        packet.WriteShort(z);
        packet.WriteByte(radius);
        packet.WriteByte(delayTenths);
        packet.WriteByte(seconds);
        packet.WriteByte(burns ? (byte)1 : (byte)0);
        return packet;
    }

    public static Packet CooldownReset(int cooldownKey)
    {
        var packet = new Packet(GameOpcodes.GS_PLAY_STYLE);
        packet.WriteByte((byte)PlayStyleSubOpcode.CooldownReset);
        packet.WriteInt(cooldownKey);
        return packet;
    }
}
