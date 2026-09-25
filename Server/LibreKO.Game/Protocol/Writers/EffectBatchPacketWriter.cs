using System.Buffers.Binary;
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

public readonly struct EffectRecord
{
    private EffectRecord(
        EffectRecordKind kind,
        byte sub,
        int skillId,
        int sourceId,
        int targetId,
        MagicPayload data,
        int[]? targets)
    {
        Kind = kind;
        Sub = sub;
        SkillId = skillId;
        SourceId = sourceId;
        TargetId = targetId;
        Data = data;
        Targets = targets;
        Wire = EffectBatchPacketWriter.Encode(this);
    }

    public EffectRecordKind Kind { get; }
    public byte Sub { get; }
    public int SkillId { get; }
    public int SourceId { get; }
    public int TargetId { get; }
    public MagicPayload Data { get; }
    public int[]? Targets { get; }
    public byte[] Wire { get; }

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

    public static int SizeOf(in EffectRecord record) => record.Wire.Length;

    public static Packet Batch(ReadOnlySpan<EffectRecord> records)
    {
        var size = CountBytes;
        foreach (ref readonly var record in records)
            size += record.Wire.Length;

        var packet = Packet.Rented(GameOpcodes.GS_EFFECT_BATCH, size);
        packet.WriteUShort((ushort)records.Length);
        foreach (ref readonly var record in records)
            packet.WriteBytes(record.Wire);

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

    public static List<Packet> AreaLegacy(in EffectRecord record)
    {
        var data = record.Data;
        var targets = record.Targets ?? [];
        var packets = new List<Packet>(targets.Length + 1);
        foreach (var targetId in targets)
            packets.Add(MagicProcessPacketWriter.Create(MagicProcessOpcode.Effecting, record.SkillId, record.SourceId, targetId, data));
        packets.Add(MagicProcessPacketWriter.Create(
            MagicProcessOpcode.Effecting, record.SkillId, record.SourceId, MagicTargetingService.AreaTargetId, data));
        return packets;
    }

    internal static byte[] Encode(in EffectRecord record)
    {
        var mask = MaskOf(record.Data);
        var wire = new byte[EncodedSize(record, mask)];
        var at = 0;
        wire[at++] = (byte)record.Kind;
        switch (record.Kind)
        {
            case EffectRecordKind.Magic:
                wire[at++] = record.Sub;
                at = PutInt(wire, at, record.SkillId);
                at = PutInt(wire, at, record.SourceId);
                at = PutInt(wire, at, record.TargetId);
                PutPayload(wire, at, record.Data, mask);
                break;
            case EffectRecordKind.AreaMagic:
                at = PutInt(wire, at, record.SkillId);
                at = PutInt(wire, at, record.SourceId);
                at = PutPayload(wire, at, record.Data, mask);
                var count = AreaTargetCount(record);
                BinaryPrimitives.WriteUInt16LittleEndian(wire.AsSpan(at), (ushort)count);
                at += CountBytes;
                for (var index = 0; index < count; index++)
                    at = PutInt(wire, at, record.Targets![index]);
                break;
            default:
                wire[at++] = record.Sub;
                at = PutInt(wire, at, record.SourceId);
                PutInt(wire, at, record.TargetId);
                break;
        }

        return wire;
    }

    private static int EncodedSize(in EffectRecord record, uint mask) => record.Kind switch
    {
        EffectRecordKind.Magic => KindBytes + sizeof(byte) + 3 * IdBytes + PayloadSize(mask),
        EffectRecordKind.AreaMagic => KindBytes + 2 * IdBytes + PayloadSize(mask)
            + CountBytes + IdBytes * AreaTargetCount(record),
        _ => KindBytes + sizeof(byte) + 2 * IdBytes,
    };

    private static int PutInt(byte[] wire, int at, int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(wire.AsSpan(at), value);
        return at + IdBytes;
    }

    private static int PutPayload(byte[] wire, int at, MagicPayload data, uint mask)
    {
        wire[at++] = (byte)mask;
        for (var index = 0; index < MagicProcessPacketWriter.PayloadSlotCount; index++)
        {
            if ((mask & (1u << index)) == 0)
                continue;

            BinaryPrimitives.WriteInt16LittleEndian(wire.AsSpan(at), (short)data[index]);
            at += SlotBytes;
        }

        return at;
    }

    private static int AreaTargetCount(in EffectRecord record) => Math.Min(record.Targets?.Length ?? 0, MaxAreaTargets);

    private static int PayloadSize(uint mask) => MaskBytes + SlotBytes * BitOperations.PopCount(mask);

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
}
