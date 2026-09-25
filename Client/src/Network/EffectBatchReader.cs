using System;
using System.IO;
using LibreKO.Domain;

namespace LibreKO.Network;

public enum EffectRecordKind : byte
{
    Magic = 0,
    AreaMagic = 1,
    Attack = 2,
}

public interface IEffectSink
{
    void Magic(int sub, int skillId, int casterId, int targetId, short[] data);
    void Attack(int result, int attackerId, int targetId);
}

public static class EffectBatchReader
{
    public const int PayloadSlots = 7;
    public const int AreaTargetId = -1;

    public static void Read(Packet batch, short[] data, IEffectSink sink)
    {
        if (batch.RemainingBytes < sizeof(ushort)) return;
        int count = batch.ReadUShort();
        for (int i = 0; i < count && batch.RemainingBytes > 0; i++)
        {
            var kind = (EffectRecordKind)batch.ReadByte();
            switch (kind)
            {
                case EffectRecordKind.Magic:
                {
                    int sub = batch.ReadByte();
                    int skillId = batch.ReadInt();
                    int casterId = batch.ReadInt();
                    int targetId = batch.ReadInt();
                    ReadPayload(batch, data);
                    sink.Magic(sub, skillId, casterId, targetId, data);
                    break;
                }
                case EffectRecordKind.AreaMagic:
                {
                    int skillId = batch.ReadInt();
                    int casterId = batch.ReadInt();
                    ReadPayload(batch, data);
                    int targets = batch.ReadUShort();
                    for (int t = 0; t < targets; t++)
                        sink.Magic(MagicSub.Effecting, skillId, casterId, batch.ReadInt(), data);
                    sink.Magic(MagicSub.Effecting, skillId, casterId, AreaTargetId, data);
                    break;
                }
                case EffectRecordKind.Attack:
                {
                    int result = batch.ReadByte();
                    int attackerId = batch.ReadInt();
                    sink.Attack(result, attackerId, batch.ReadInt());
                    break;
                }
                default:
                    throw new InvalidDataException($"Effect batch record {i} has unknown kind {(byte)kind}");
            }
        }
    }

    private static void ReadPayload(Packet batch, short[] data)
    {
        Array.Clear(data);
        int mask = batch.ReadByte();
        for (int slot = 0; slot < PayloadSlots; slot++)
        {
            if ((mask & (1 << slot)) != 0)
                data[slot] = batch.ReadShort();
        }
    }
}
