using System.Numerics;
using System.Runtime.CompilerServices;
using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.Protocol.Writers;

public enum EffectRecordKind : byte
{
    Magic = 0,
    AreaMagic = 1,
    Attack = 2,
}

[InlineArray(MagicProcessPacketWriter.PayloadSlotCount)]
public struct MagicPayload
{
    private int _slot;

    public static MagicPayload From(ReadOnlySpan<int> data)
    {
        var payload = new MagicPayload();
        for (var index = 0; index < MagicProcessPacketWriter.PayloadSlotCount && index < data.Length; index++)
            payload[index] = data[index];
        return payload;
    }
}

public readonly struct EffectRecord(
    EffectRecordKind kind,
    byte sub,
    int skillId,
    int sourceId,
    int targetId,
    MagicPayload data,
    int[]? targets)
{
    public EffectRecordKind Kind { get; } = kind;
    public byte Sub { get; } = sub;
    public int SkillId { get; } = skillId;
    public int SourceId { get; } = sourceId;
    public int TargetId { get; } = targetId;
    public MagicPayload Data { get; } = data;
    public int[]? Targets { get; } = targets;

    public static EffectRecord Magic(MagicProcessOpcode sub, int skillId, int casterId, int targetId, ReadOnlySpan<int> data) =>
        new(EffectRecordKind.Magic, (byte)sub, skillId, casterId, targetId, MagicPayload.From(data), null);

    public static EffectRecord AreaMagic(int skillId, int casterId, int[] targets, ReadOnlySpan<int> data) =>
        new(EffectRecordKind.AreaMagic, (byte)MagicProcessOpcode.Effecting, skillId, casterId,
            MagicTargetingService.AreaTargetId, MagicPayload.From(data), targets);

    public static EffectRecord Attack(AttackResult result, int attackerId, int targetId) =>
        new(EffectRecordKind.Attack, (byte)result, 0, attackerId, targetId, default, null);
}

public static class EffectBatchPacketWriter
{
    public const int MaxBatchBytes = 16 * 1024;
    public const int MaxAreaTargets = 1024;

    private const int CountBytes = sizeof(ushort);
    private const int KindBytes = sizeof(byte);
    private const int IdBytes = sizeof(int);
    private const int MaskBytes = sizeof(byte);
    private const int SlotBytes = sizeof(short);

    public static int SizeOf(in EffectRecord record) => record.Kind switch
    {
        EffectRecordKind.Magic => KindBytes + sizeof(byte) + 3 * IdBytes + PayloadSize(record.Data),
        EffectRecordKind.AreaMagic => KindBytes + 2 * IdBytes + PayloadSize(record.Data)
            + CountBytes + IdBytes * AreaTargetCount(record),
        _ => KindBytes + sizeof(byte) + 2 * IdBytes,
    };

    public static Packet Batch(ReadOnlySpan<EffectRecord> records)
    {
        var packet = new Packet(GameOpcodes.GS_EFFECT_BATCH);
        packet.WriteUShort((ushort)records.Length);
        foreach (ref readonly var record in records)
        {
            packet.WriteByte((byte)record.Kind);
            switch (record.Kind)
            {
                case EffectRecordKind.Magic:
                    packet.WriteByte(record.Sub);
                    packet.WriteInt(record.SkillId);
                    packet.WriteInt(record.SourceId);
                    packet.WriteInt(record.TargetId);
                    WritePayload(packet, record.Data);
                    break;
                case EffectRecordKind.AreaMagic:
                    packet.WriteInt(record.SkillId);
                    packet.WriteInt(record.SourceId);
                    WritePayload(packet, record.Data);
                    var count = AreaTargetCount(record);
                    packet.WriteUShort((ushort)count);
                    for (var index = 0; index < count; index++)
                        packet.WriteInt(record.Targets![index]);
                    break;
                default:
                    packet.WriteByte(record.Sub);
                    packet.WriteInt(record.SourceId);
                    packet.WriteInt(record.TargetId);
                    break;
            }
        }

        return packet;
    }

    public static Packet Legacy(in EffectRecord record)
    {
        if (record.Kind == EffectRecordKind.Attack)
            return AttackPacketWriter.Create((AttackResult)record.Sub, record.SourceId, record.TargetId);

        var data = record.Data;
        return MagicProcessPacketWriter.Create(
            (MagicProcessOpcode)record.Sub, record.SkillId, record.SourceId, record.TargetId, data);
    }

    private static int AreaTargetCount(in EffectRecord record) => Math.Min(record.Targets?.Length ?? 0, MaxAreaTargets);

    private static int PayloadSize(MagicPayload data) => MaskBytes + SlotBytes * BitOperations.PopCount(MaskOf(data));

    private static uint MaskOf(MagicPayload data)
    {
        var mask = 0u;
        for (var index = 0; index < MagicProcessPacketWriter.PayloadSlotCount; index++)
        {
            if ((short)data[index] != 0)
                mask |= 1u << index;
        }

        return mask;
    }

    private static void WritePayload(Packet packet, MagicPayload data)
    {
        var mask = MaskOf(data);
        packet.WriteByte((byte)mask);
        for (var index = 0; index < MagicProcessPacketWriter.PayloadSlotCount; index++)
        {
            if ((mask & (1u << index)) != 0)
                packet.WriteShort((short)data[index]);
        }
    }
}
