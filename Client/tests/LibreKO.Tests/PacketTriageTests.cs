using LibreKO.Domain;
using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class PacketTriageTests
{
    private const int Self = 7;
    private const int Other = 42;
    private const int SkillId = 108_001;

    private static Packet Attack(int attacker, int target)
    {
        var p = new Packet(GameOpcodes.GS_ATTACK);
        p.WriteByte(1);
        p.WriteByte(1);
        p.WriteInt(attacker);
        p.WriteInt(target);
        return p;
    }

    private static Packet Magic(byte sub, int caster, int target)
    {
        var p = new Packet(GameOpcodes.GS_MAGIC_PROCESS);
        p.WriteByte(sub);
        p.WriteInt(SkillId);
        p.WriteInt(caster);
        p.WriteInt(target);
        return p;
    }

    private static Packet Subject(GameOpcodes op, int id)
    {
        var p = new Packet(op);
        p.WriteInt(id);
        return p;
    }

    [Theory]
    [InlineData(GameOpcodes.GS_HP_CHANGE)]
    [InlineData(GameOpcodes.GS_MSP_CHANGE)]
    [InlineData(GameOpcodes.GS_PING)]
    [InlineData(GameOpcodes.GS_ITEM_MOVE)]
    [InlineData(GameOpcodes.GS_WAREHOUSE)]
    [InlineData(GameOpcodes.GS_SELECT_MSG)]
    public void OwnStateAndRepliesArePriority(GameOpcodes op) =>
        Assert.Equal(PacketLane.Priority, PacketTriage.Lane(new Packet(op), Self));

    [Theory]
    [InlineData(GameOpcodes.GS_MOVE)]
    [InlineData(GameOpcodes.GS_USER_INOUT)]
    [InlineData(GameOpcodes.GS_NPC_INOUT)]
    [InlineData(GameOpcodes.GS_REGIONCHANGE)]
    [InlineData(GameOpcodes.GS_CHAT)]
    [InlineData(GameOpcodes.GS_MERCHANT_INOUT)]
    [InlineData(GameOpcodes.GS_EFFECT_BATCH)]
    public void WorldTrafficKeepsItsOrder(GameOpcodes op) =>
        Assert.Equal(PacketLane.World, PacketTriage.Lane(new Packet(op), Self));

    [Theory]
    [InlineData(GameOpcodes.GS_ZONE_CHANGE)]
    [InlineData(GameOpcodes.GS_MYINFO)]
    [InlineData(GameOpcodes.GS_WARP)]
    [InlineData(GameOpcodes.GS_REGENE)]
    public void SceneResetsAreBarriers(GameOpcodes op) =>
        Assert.Equal(PacketLane.Barrier, PacketTriage.Lane(new Packet(op), Self));

    [Fact]
    public void CombatInvolvingTheOwnCharacterIsPriority()
    {
        Assert.Equal(PacketLane.Priority, PacketTriage.Lane(Attack(Self, Other), Self));
        Assert.Equal(PacketLane.Priority, PacketTriage.Lane(Attack(Other, Self), Self));
        Assert.Equal(PacketLane.Priority, PacketTriage.Lane(Magic(MagicSub.Casting, Self, Other), Self));
        Assert.Equal(PacketLane.Priority, PacketTriage.Lane(Magic(MagicSub.Effecting, Other, Self), Self));
        Assert.Equal(PacketLane.Priority, PacketTriage.Lane(Subject(GameOpcodes.GS_DEAD, Self), Self));
        Assert.Equal(PacketLane.Priority, PacketTriage.Lane(Subject(GameOpcodes.GS_STATE_CHANGE, Self), Self));
    }

    [Fact]
    public void CombatBetweenOthersIsWorldTraffic()
    {
        Assert.Equal(PacketLane.World, PacketTriage.Lane(Attack(Other, Other + 1), Self));
        Assert.Equal(PacketLane.World, PacketTriage.Lane(Magic(MagicSub.Casting, Other, Other + 1), Self));
        Assert.Equal(PacketLane.World, PacketTriage.Lane(Subject(GameOpcodes.GS_DEAD, Other), Self));
    }

    [Fact]
    public void AnExpiredOwnBuffIsPriority()
    {
        var p = new Packet(GameOpcodes.GS_MAGIC_PROCESS);
        p.WriteByte(MagicSub.DurationExpired);
        p.WriteByte(1);

        Assert.Equal(PacketLane.Priority, PacketTriage.Lane(p, Self));
    }

    [Fact]
    public void NothingIsPromotedBeforeTheCharacterIsKnown()
    {
        Assert.Equal(PacketLane.World, PacketTriage.Lane(Attack(0, Other), 0));
    }

    [Fact]
    public void TriageDoesNotConsumeThePacket()
    {
        var p = Attack(Other, Self);
        PacketTriage.Lane(p, Self);

        Assert.Equal(10, p.RemainingBytes);
    }

    [Theory]
    [InlineData(GameOpcodes.GS_MOVE, true)]
    [InlineData(GameOpcodes.GS_ATTACK, true)]
    [InlineData(GameOpcodes.GS_EFFECT_BATCH, true)]
    [InlineData(GameOpcodes.GS_HP_CHANGE, true)]
    [InlineData(GameOpcodes.GS_CORPSE, false)]
    [InlineData(GameOpcodes.GS_ZONE_CHANGE, false)]
    [InlineData(GameOpcodes.GS_STEALTH, false)]
    public void OnlyPacketsThatOrderTheirOwnMovesSkipTheMoveFlush(GameOpcodes op, bool keeps) =>
        Assert.Equal(keeps, PacketTriage.KeepsMoveOrder(op));
}
