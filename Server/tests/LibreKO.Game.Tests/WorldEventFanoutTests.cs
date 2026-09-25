using FluentAssertions;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;

namespace LibreKO.Game.Tests;

public class WorldEventFanoutTests
{
    private const float Z = 100f;
    private const float CasterX = 100f;
    private const float NearX = 110f;
    private const float FarX = 180f;
    private const int Skill = 107705;
    private const int OtherSkill = 107710;
    private const int Cap = 50;
    private const float CastingReach = 40f;
    private const int Congested = 2000;
    private const int QueueLimit = 100;

    private static InterestWorld CappedWorld(Action<InterestSettings>? more = null) => new(interest =>
    {
        interest.VisiblePlayerCap = Cap;
        interest.CastingDistance = CastingReach;
        interest.DroppableQueueLimit = QueueLimit;
        more?.Invoke(interest);
    });

    private static InterestWorld BatchedWorld(int bytesPerSecond = InterestSettings.NoByteBudget) => CappedWorld(interest =>
    {
        interest.BatchEffects = true;
        interest.EffectBytesPerSecond = bytesPerSecond;
    });

    [Fact]
    public void WithoutACapEveryNearbyPlayerGetsTheOldPacket()
    {
        var world = new InterestWorld();
        var caster = world.Join(1, CasterX, Z);
        var far = world.Join(2, FarX, Z);

        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);

        Magic(world.Received(far)).Should().Equal((MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId));
        Magic(world.Received(caster)).Should().ContainSingle();
    }

    [Fact]
    public void APlayerWhoDoesNotShowTheCasterGetsNothingButTheTargetAlwaysDoes()
    {
        var world = CappedWorld();
        var caster = world.Join(1, CasterX, Z);
        var target = world.Join(2, NearX, Z);
        var bystander = world.Join(3, NearX, Z + 1);
        var watcher = world.Join(4, NearX, Z + 2);
        InterestWorld.Show(watcher, caster);

        world.Events.Magic(caster, MagicProcessOpcode.Effecting, Skill, caster.CharacterId, target.CharacterId);

        Magic(world.Received(target)).Should().ContainSingle();
        Magic(world.Received(watcher)).Should().ContainSingle();
        Magic(world.Received(bystander)).Should().BeEmpty();
    }

    [Fact]
    public void APartyMemberSeesTheCastEvenWhenTheCasterIsNotInItsSet()
    {
        var world = CappedWorld();
        var caster = world.Join(1, CasterX, Z);
        var member = world.Join(2, FarX, Z);
        var party = world.Sessions.Parties.CreateParty((short)caster.CharacterId);
        party.TryAddMember((short)member.CharacterId);
        caster.PartyIndex = party.Index;
        member.PartyIndex = party.Index;

        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);

        Magic(world.Received(member)).Should().ContainSingle();
    }

    [Fact]
    public void TheCastingPhaseOnlyReachesNearViewersButTheEffectReachesEveryone()
    {
        var world = CappedWorld();
        var caster = world.Join(1, CasterX, Z);
        var near = world.Join(2, NearX, Z);
        var far = world.Join(3, FarX, Z);
        InterestWorld.Show(near, caster);
        InterestWorld.Show(far, caster);

        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);
        world.Events.Magic(caster, MagicProcessOpcode.Effecting, Skill, caster.CharacterId, caster.CharacterId);

        Magic(world.Received(near)).Select(m => m.Sub).Should().Equal(MagicProcessOpcode.Casting, MagicProcessOpcode.Effecting);
        Magic(world.Received(far)).Select(m => m.Sub).Should().Equal(MagicProcessOpcode.Effecting);
    }

    [Fact]
    public void AFailOnlyGoesToViewersThatSawTheCasting()
    {
        var world = CappedWorld();
        var caster = world.Join(1, CasterX, Z);
        var near = world.Join(2, NearX, Z);
        var far = world.Join(3, FarX, Z);
        InterestWorld.Show(near, caster);
        InterestWorld.Show(far, caster);

        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);
        world.Events.Magic(caster, MagicProcessOpcode.Fail, Skill, caster.CharacterId, caster.CharacterId, includeSubject: false);

        Magic(world.Received(near)).Select(m => m.Sub).Should().Equal(MagicProcessOpcode.Casting, MagicProcessOpcode.Fail);
        Magic(world.Received(far)).Should().BeEmpty();
    }

    [Fact]
    public void ACongestedViewerLosesCosmeticEventsButKeepsItsOwn()
    {
        var world = CappedWorld();
        var caster = world.Join(1, CasterX, Z);
        var target = world.Join(2, NearX, Z);
        var watcher = world.Join(3, NearX, Z + 1);
        InterestWorld.Show(watcher, caster);
        InterestWorld.Congest(watcher, Congested);
        InterestWorld.Congest(target, Congested);

        world.Events.Magic(caster, MagicProcessOpcode.Effecting, Skill, caster.CharacterId, target.CharacterId);

        Magic(world.Received(watcher)).Should().BeEmpty();
        Magic(world.Received(target)).Should().ContainSingle();
    }

    [Fact]
    public void ABatchingViewerGetsOneCompactPacketOnTheTickAndOthersGetTheOldPacketAtOnce()
    {
        var world = BatchedWorld();
        var caster = world.Join(1, CasterX, Z);
        var batching = world.Join(2, NearX, Z);
        var legacy = world.Join(3, NearX, Z + 1);
        batching.Interest.AcceptsEffectBatch = true;
        InterestWorld.Show(batching, caster);
        InterestWorld.Show(legacy, caster);

        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);
        world.Events.Attack(caster, AttackResult.Succeeded, legacy.CharacterId);

        world.Received(batching).Should().BeEmpty();
        Magic(world.Received(legacy)).Should().ContainSingle();
        world.Received(legacy).Should().Contain(p => p.GetOpcode() == (byte)GameOpcodes.GS_ATTACK);

        world.Events.Flush();

        var batch = world.Received(batching).Should().ContainSingle().Which;
        Records(batch).Should().Equal(
            $"magic {MagicProcessOpcode.Casting} {Skill} {caster.CharacterId}>{caster.CharacterId}",
            $"attack {AttackResult.Succeeded} {caster.CharacterId}>{legacy.CharacterId}");
    }

    [Fact]
    public void AnAreaCastIsOneRecordForABatchingViewerAndOnePacketPerTargetForTheOthers()
    {
        var world = BatchedWorld();
        var caster = world.Join(1, CasterX, Z);
        var batching = world.Join(2, NearX, Z);
        var legacy = world.Join(3, NearX, Z + 1);
        batching.Interest.AcceptsEffectBatch = true;
        InterestWorld.Show(batching, caster);
        InterestWorld.Show(legacy, caster);

        world.Events.AreaMagic(caster, Skill, [batching.CharacterId, legacy.CharacterId], [101, 0, 102]);
        world.Events.Flush();

        Magic(world.Received(legacy)).Select(m => m.Target)
            .Should().Equal(batching.CharacterId, legacy.CharacterId, MagicTargetingService.AreaTargetId);
        Records(world.Received(batching).Single())
            .Should().Equal($"area {Skill} {caster.CharacterId} [{batching.CharacterId},{legacy.CharacterId}] 101,0,102");
    }

    [Fact]
    public void ACastingAndItsFailInTheSameTickCancelOut()
    {
        var world = BatchedWorld();
        var caster = world.Join(1, CasterX, Z);
        var batching = world.Join(2, NearX, Z);
        batching.Interest.AcceptsEffectBatch = true;
        InterestWorld.Show(batching, caster);

        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);
        world.Events.Magic(caster, MagicProcessOpcode.Fail, Skill, caster.CharacterId, caster.CharacterId, includeSubject: false);
        world.Events.Flush();

        world.Received(batching).Should().BeEmpty();
    }

    [Fact]
    public void TheByteBudgetPrefersNearEventsAndLetsStarvedFarOnesThroughLater()
    {
        var world = BatchedWorld(bytesPerSecond: 40);
        var viewer = world.Join(1, CasterX, Z);
        var near = world.Join(2, NearX, Z);
        var far = world.Join(3, FarX, Z);
        viewer.Interest.AcceptsEffectBatch = true;
        InterestWorld.Show(viewer, near, far);
        var seen = new List<string>();

        for (var tick = 0; tick < 20; tick++)
        {
            world.Events.Magic(far, MagicProcessOpcode.Effecting, Skill, far.CharacterId, far.CharacterId);
            world.Events.Magic(near, MagicProcessOpcode.Effecting, OtherSkill, near.CharacterId, near.CharacterId);
            world.Clock.Advance(InterestWorld.BroadcastTick);
            world.Events.Flush();
            foreach (var packet in world.Received(viewer))
                seen.AddRange(Records(packet));
            world.Forget(viewer);
        }

        var fromNear = seen.Count(record => record.Contains($"{near.CharacterId}>"));
        var fromFar = seen.Count(record => record.Contains($"{far.CharacterId}>"));
        fromNear.Should().BeGreaterThan(fromFar);
        fromFar.Should().BeGreaterThan(0, "a far caster starved long enough still gets a turn");
        (fromNear + fromFar).Should().BeLessThan(40, "the budget holds back part of the traffic");
    }

    [Fact]
    public void AnEffectClosingACastingTheViewerSawIsNeverDroppedByTheBudget()
    {
        var world = BatchedWorld(bytesPerSecond: 1);
        var caster = world.Join(1, CasterX, Z);
        var viewer = world.Join(2, NearX, Z);
        viewer.Interest.AcceptsEffectBatch = true;
        InterestWorld.Show(viewer, caster);
        var casting = EffectRecord.Magic(MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId, default);
        viewer.Interest.Effects.AdmitImmediate(casting).Should().BeTrue();

        world.Events.Magic(caster, MagicProcessOpcode.Effecting, Skill, caster.CharacterId, caster.CharacterId);
        world.Clock.Advance(InterestWorld.BroadcastTick);
        world.Events.Flush();

        Records(world.Received(viewer).Single()).Should().ContainSingle();
    }

    [Fact]
    public void AStateChangeReachesACongestedViewerAndSurvivesTheBudget()
    {
        var world = BatchedWorld(bytesPerSecond: 1);
        var caster = world.Join(1, CasterX, Z);
        var corpse = world.Join(2, NearX, Z);
        var batching = world.Join(3, NearX, Z + 1);
        var legacy = world.Join(4, NearX, Z + 2);
        batching.Interest.AcceptsEffectBatch = true;
        InterestWorld.Show(batching, corpse);
        InterestWorld.Show(legacy, corpse);
        InterestWorld.Congest(batching, Congested);
        InterestWorld.Congest(legacy, Congested);

        world.Events.Magic(corpse, MagicProcessOpcode.Effecting, Skill, caster.CharacterId, corpse.CharacterId, [0, 1], changesState: true);
        world.Events.Magic(corpse, MagicProcessOpcode.Effecting, OtherSkill, caster.CharacterId, corpse.CharacterId, [0, 1]);
        world.Clock.Advance(InterestWorld.BroadcastTick);
        world.Events.Flush();

        Magic(world.Received(legacy)).Select(m => m.Skill).Should().Equal(Skill);
        Magic(world.Received(batching)).Select(m => m.Skill).Should().Equal(Skill);
        world.Received(batching).Should().NotContain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_EFFECT_BATCH);
    }

    [Fact]
    public void AnAreaVictimThatCannotSeeTheCasterStillGetsTheEffect()
    {
        var world = BatchedWorld();
        var caster = world.Join(1, CasterX, Z);
        var victim = world.Join(2, NearX, Z);
        victim.Interest.AcceptsEffectBatch = true;

        world.Events.AreaMagic(caster, Skill, [victim.CharacterId], [101, 0, 102]);
        world.Events.Flush();

        Records(world.Received(victim).Single())
            .Should().Equal($"area {Skill} {caster.CharacterId} [{victim.CharacterId}] 101,0,102");
    }

    [Fact]
    public void AReleaseAfterTheViewerStartsTargetingTheCasterWaitsBehindTheBatchedCasting()
    {
        var world = BatchedWorld();
        var caster = world.Join(1, CasterX, Z);
        var viewer = world.Join(2, NearX, Z);
        viewer.Interest.AcceptsEffectBatch = true;
        InterestWorld.Show(viewer, caster);

        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);
        world.Policy.NoteTarget(viewer, caster.CharacterId);
        world.Events.Magic(caster, MagicProcessOpcode.Fail, Skill, caster.CharacterId, caster.CharacterId, includeSubject: false);

        world.Received(viewer).Should().BeEmpty("the fail must not overtake the casting still in the outbox");
        world.Events.Flush();
        world.Received(viewer).Should().BeEmpty("a casting and its fail in one tick cancel out");
    }

    [Fact]
    public void AFailClosingACastingTheViewerSawIsNotSkippedForCongestion()
    {
        var world = CappedWorld();
        var caster = world.Join(1, CasterX, Z);
        var viewer = world.Join(2, NearX, Z);
        InterestWorld.Show(viewer, caster);

        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);
        InterestWorld.Congest(viewer, Congested);
        world.Events.Magic(caster, MagicProcessOpcode.Effecting, OtherSkill, caster.CharacterId, caster.CharacterId);
        world.Events.Magic(caster, MagicProcessOpcode.Fail, Skill, caster.CharacterId, caster.CharacterId, includeSubject: false);

        Magic(world.Received(viewer)).Select(m => m.Sub).Should().Equal(MagicProcessOpcode.Casting, MagicProcessOpcode.Fail);
    }

    [Fact]
    public void ACasterLeavingTheSetForgetsItsOpenCastsSoALaterFailIsNotSent()
    {
        var world = CappedWorld();
        var caster = world.Join(1, CasterX, Z);
        var viewer = world.Join(2, NearX, Z);
        InterestWorld.Show(viewer, caster);
        world.Events.Magic(caster, MagicProcessOpcode.Casting, Skill, caster.CharacterId, caster.CharacterId);

        InterestWorld.Show(viewer);
        InterestWorld.Show(viewer, caster);
        world.Forget(viewer);
        world.Events.Magic(caster, MagicProcessOpcode.Fail, Skill, caster.CharacterId, caster.CharacterId, includeSubject: false);

        Magic(world.Received(viewer)).Should().BeEmpty();
    }

    [Fact]
    public void APlayerOnlyCountsAsShownOnceItsAppearanceIsQueued()
    {
        var world = new InterestWorld();
        var user = world.Join(1, CasterX, Z);
        var visible = new VisiblePlayers(world.Join(2, CasterX, Z), _ => { });
        var shownDuringShow = true;

        visible.Admit(user, always: true, Cap, () => shownDuringShow = visible.Contains(user.CharacterId));
        shownDuringShow.Should().BeFalse();
        visible.Contains(user.CharacterId).Should().BeTrue();

        visible.Reconcile(_ => [], long.MaxValue, _ => { });
        var shownDuringApply = true;
        visible.Reconcile(_ => [user], long.MaxValue, _ => shownDuringApply = visible.Contains(user.CharacterId));
        shownDuringApply.Should().BeFalse();
        visible.Contains(user.CharacterId).Should().BeTrue();
    }

    [Fact]
    public void TheCompactRecordSizeMatchesItsBytes()
    {
        EffectRecord[] records =
        [
            EffectRecord.Magic(MagicProcessOpcode.Effecting, Skill, 1, 2, [0, 1, 0, 30, 0, 0, 0]),
            EffectRecord.AreaMagic(Skill, 1, [2, 3, 4], [101, 0, 102]),
            EffectRecord.Attack(AttackResult.Succeeded, 1, 2),
        ];

        var packet = EffectBatchPacketWriter.Batch(records);

        packet.GetLength().Should().Be(sizeof(ushort) + records.Sum(record => EffectBatchPacketWriter.SizeOf(record)));
        EffectBatchPacketWriter.SizeOf(records[0]).Should().BeLessThan(
            MagicProcessPacketWriter.Create(MagicProcessOpcode.Effecting, Skill, 1, 2, [0, 1, 0, 30]).GetLength() / 2);
    }

    [Fact]
    public void AnEffectRecordStillBuildsTheExactOldPacket()
    {
        int[] data = [0, 1, 0, 30, 0, 45, 0];
        var record = EffectRecord.Magic(MagicProcessOpcode.Effecting, Skill, 70_000, 70_001, data);

        EffectBatchPacketWriter.Legacy(record).GetBytes().Should().Equal(
            MagicProcessPacketWriter.Create(MagicProcessOpcode.Effecting, Skill, 70_000, 70_001, data).GetBytes());
    }

    private static List<(MagicProcessOpcode Sub, int Skill, int Caster, int Target)> Magic(List<Packet> packets)
    {
        var magic = new List<(MagicProcessOpcode, int, int, int)>();
        foreach (var packet in packets.Where(p => p.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS))
        {
            packet.ResetOffset();
            magic.Add(((MagicProcessOpcode)packet.ReadByte(), packet.ReadInt(), packet.ReadInt(), packet.ReadInt()));
        }

        return magic;
    }

    private static List<string> Records(Packet batch)
    {
        batch.GetOpcode().Should().Be((byte)GameOpcodes.GS_EFFECT_BATCH);
        batch.ResetOffset();
        var records = new List<string>();
        var count = batch.ReadUShort();
        for (var index = 0; index < count; index++)
        {
            switch ((EffectRecordKind)batch.ReadByte())
            {
                case EffectRecordKind.Magic:
                    var sub = (MagicProcessOpcode)batch.ReadByte();
                    var skill = batch.ReadInt();
                    var caster = batch.ReadInt();
                    var target = batch.ReadInt();
                    ReadPayload(batch);
                    records.Add($"magic {sub} {skill} {caster}>{target}");
                    break;
                case EffectRecordKind.AreaMagic:
                    var areaSkill = batch.ReadInt();
                    var areaCaster = batch.ReadInt();
                    var payload = ReadPayload(batch);
                    var targets = Enumerable.Range(0, batch.ReadUShort()).Select(_ => batch.ReadInt()).ToList();
                    records.Add($"area {areaSkill} {areaCaster} [{string.Join(",", targets)}] {string.Join(",", payload.Take(3))}");
                    break;
                case EffectRecordKind.Attack:
                    var result = (AttackResult)batch.ReadByte();
                    records.Add($"attack {result} {batch.ReadInt()}>{batch.ReadInt()}");
                    break;
            }
        }

        return records;
    }

    private static short[] ReadPayload(Packet batch)
    {
        var data = new short[MagicProcessPacketWriter.PayloadSlotCount];
        var mask = batch.ReadByte();
        for (var slot = 0; slot < data.Length; slot++)
        {
            if ((mask & (1 << slot)) != 0)
                data[slot] = batch.ReadShort();
        }

        return data;
    }
}
