using LibreKO.Domain;
using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class EffectBatchReaderTests
{
    private const int Skill = 107_705;
    private const int Caster = 9_001;
    private const int Target = 9_002;
    private const int OtherTarget = 9_003;
    private const byte Succeeded = 1;

    private sealed class Sink : IEffectSink
    {
        public readonly List<string> Seen = new();

        public void Magic(int sub, int skillId, int casterId, int targetId, short[] data) =>
            Seen.Add($"magic {sub} {skillId} {casterId}>{targetId} [{string.Join(",", data)}]");

        public void Attack(int result, int attackerId, int targetId) =>
            Seen.Add($"attack {result} {attackerId}>{targetId}");
    }

    private static Packet Batch(ushort count)
    {
        var p = new Packet(GameOpcodes.GS_EFFECT_BATCH);
        p.WriteUShort(count);
        return p;
    }

    private static void WritePayload(Packet p, params (int Slot, short Value)[] slots)
    {
        byte mask = 0;
        foreach (var (slot, _) in slots) mask |= (byte)(1 << slot);
        p.WriteByte(mask);
        foreach (var (_, value) in slots.OrderBy(s => s.Slot)) p.WriteShort(value);
    }

    private static List<string> Read(Packet p)
    {
        var sink = new Sink();
        EffectBatchReader.Read(p, new short[EffectBatchReader.PayloadSlots], sink);
        return sink.Seen;
    }

    [Fact]
    public void AMagicRecordRestoresOnlyTheSlotsItCarries()
    {
        var p = Batch(2);
        p.WriteByte((byte)EffectRecordKind.Magic);
        p.WriteByte((byte)MagicSub.Effecting);
        p.WriteInt(Skill);
        p.WriteInt(Caster);
        p.WriteInt(Target);
        WritePayload(p, (1, 1), (3, 30));
        p.WriteByte((byte)EffectRecordKind.Magic);
        p.WriteByte((byte)MagicSub.Casting);
        p.WriteInt(Skill);
        p.WriteInt(Caster);
        p.WriteInt(Target);
        WritePayload(p);

        Assert.Equal(
            [$"magic {MagicSub.Effecting} {Skill} {Caster}>{Target} [0,1,0,30,0,0,0]",
             $"magic {MagicSub.Casting} {Skill} {Caster}>{Target} [0,0,0,0,0,0,0]"],
            Read(p));
    }

    [Fact]
    public void AnAreaRecordHitsEveryTargetThenTheArea()
    {
        var p = Batch(1);
        p.WriteByte((byte)EffectRecordKind.AreaMagic);
        p.WriteInt(Skill);
        p.WriteInt(Caster);
        WritePayload(p, (0, 400), (2, 300));
        p.WriteUShort(2);
        p.WriteInt(Target);
        p.WriteInt(OtherTarget);

        Assert.Equal(
            [$"magic {MagicSub.Effecting} {Skill} {Caster}>{Target} [400,0,300,0,0,0,0]",
             $"magic {MagicSub.Effecting} {Skill} {Caster}>{OtherTarget} [400,0,300,0,0,0,0]",
             $"magic {MagicSub.Effecting} {Skill} {Caster}>{EffectBatchReader.AreaTargetId} [400,0,300,0,0,0,0]"],
            Read(p));
    }

    [Fact]
    public void AnAttackRecordReadsResultAndBothSides()
    {
        var p = Batch(1);
        p.WriteByte((byte)EffectRecordKind.Attack);
        p.WriteByte(Succeeded);
        p.WriteInt(Caster);
        p.WriteInt(Target);

        Assert.Equal([$"attack {Succeeded} {Caster}>{Target}"], Read(p));
    }

    [Fact]
    public void AnUnknownRecordKindStopsTheBatch()
    {
        var p = Batch(1);
        p.WriteByte(0xFF);

        Assert.Throws<InvalidDataException>(() => Read(p));
    }
}
