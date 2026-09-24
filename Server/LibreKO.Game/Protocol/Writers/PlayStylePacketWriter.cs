using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.Protocol.Writers;

public static class PlayStylePacketWriter
{
    public readonly record struct LayoutEntry(int SkillId, byte Page, byte Style, byte Requirement);

    public readonly record struct StyleEntry(byte Style, byte Level, long Experience, long RequiredExperience);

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
        }

        return packet;
    }

    public static Packet State(byte activeStyle, IReadOnlyList<StyleEntry> styles)
    {
        var packet = new Packet(GameOpcodes.GS_PLAY_STYLE);
        packet.WriteByte((byte)PlayStyleSubOpcode.State);
        packet.WriteByte(activeStyle);
        packet.WriteByte((byte)styles.Count);
        foreach (var style in styles)
        {
            packet.WriteByte(style.Style);
            packet.WriteByte(style.Level);
            packet.WriteLong(style.Experience);
            packet.WriteLong(style.RequiredExperience);
        }

        return packet;
    }
}
