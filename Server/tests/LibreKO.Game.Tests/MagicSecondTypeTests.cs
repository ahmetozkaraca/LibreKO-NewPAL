using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using NSubstitute;
using Xunit;

using LibreKO.Game.Configuration;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Tests;

public class MagicSecondTypeTests
{
    private const int SkillId = 103007;
    private const int TargetId = 42;

    [Fact]
    public async Task ADamageOverTimeSkillWithABuffRunsBothOfItsTypes()
    {
        var (execution, combat, status, movement) = CreateExecutionService();
        var magic = new MagicData { Id = SkillId, Type1 = 3, Type2 = 4 };

        await execution.ExecuteAsync(null!, magic, SkillId, TargetId, new int[7], MagicCharge.Prepaid);

        await combat.Received(1).ExecuteAsync(
            Arg.Any<UserSession>(), magic, MagicSkillType.OverTime, SkillId, TargetId, Arg.Any<int[]>(), Arg.Any<MagicCharge>());
        await status.Received(1).ExecuteAsync(
            Arg.Any<UserSession>(), magic, MagicSkillType.Buff, SkillId, TargetId, Arg.Any<int[]>(), Arg.Any<MagicCharge>());
        await movement.DidNotReceiveWithAnyArgs().ExecuteAsync(default!, default!, 0, 0, default!, default!);
    }

    [Fact]
    public async Task ASkillWithOneTypeRunsOnlyThatType()
    {
        var (execution, combat, status, _) = CreateExecutionService();
        var magic = new MagicData { Id = SkillId, Type1 = 1, Type2 = 0 };

        await execution.ExecuteAsync(null!, magic, SkillId, TargetId, new int[7], MagicCharge.Prepaid);

        await combat.Received(1).ExecuteAsync(
            Arg.Any<UserSession>(), magic, MagicSkillType.Melee, SkillId, TargetId, Arg.Any<int[]>(), Arg.Any<MagicCharge>());
        await status.DidNotReceiveWithAnyArgs().ExecuteAsync(default!, default!, 0, 0, 0, default!, default!);
    }

    [Fact]
    public async Task EachTypeIsToldWhichTypeItIsRunningAs()
    {
        var (execution, combat, status, _) = CreateExecutionService();
        var magic = new MagicData { Id = SkillId, Type1 = 6, Type2 = 4 };

        await execution.ExecuteAsync(null!, magic, SkillId, TargetId, new int[7], MagicCharge.Prepaid);

        await status.Received(1).ExecuteAsync(
            Arg.Any<UserSession>(), magic, MagicSkillType.Transform, SkillId, TargetId, Arg.Any<int[]>(), Arg.Any<MagicCharge>());
        await status.Received(1).ExecuteAsync(
            Arg.Any<UserSession>(), magic, MagicSkillType.Buff, SkillId, TargetId, Arg.Any<int[]>(), Arg.Any<MagicCharge>());
        await combat.DidNotReceiveWithAnyArgs().ExecuteAsync(default!, default!, 0, 0, 0, default!, default!);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task AnArrowsCurseLandsOnlyWithTheArrow(bool hit, int curses)
    {
        var tactics = Substitute.For<ICombatTactics>();
        tactics.RidesOnHit(SkillId).Returns(true);
        var (execution, combat, status, _) = CreateExecutionService(tactics);
        var magic = new MagicData { Id = SkillId, Type1 = 1, Type2 = 4 };
        combat.ExecuteAsync(default!, default!, default, default, default, default!, default!).ReturnsForAnyArgs(hit);

        await execution.ExecuteAsync(null!, magic, SkillId, TargetId, new int[7], MagicCharge.Prepaid);

        await status.Received(curses).ExecuteAsync(
            Arg.Any<UserSession>(), magic, MagicSkillType.Buff, SkillId, TargetId, Arg.Any<int[]>(), Arg.Any<MagicCharge>());
    }

    private static (IMagicExecutionService Execution,
                    IMagicCombatEffectService Combat,
                    IMagicStatusEffectService Status,
                    IMagicMovementEffectService Movement) CreateExecutionService(ICombatTactics? tactics = null)
    {
        var combat = Substitute.For<IMagicCombatEffectService>();
        var status = Substitute.For<IMagicStatusEffectService>();
        var movement = Substitute.For<IMagicMovementEffectService>();

        var gameData = Substitute.For<IGameDataService>();
        gameData.MagicType1Table.Returns(new Dictionary<int, MagicType1Data> { [SkillId] = new() { Id = SkillId } });
        gameData.MagicType3Table.Returns(new Dictionary<int, MagicType3Data> { [SkillId] = new() { Id = SkillId } });
        gameData.MagicType4Table.Returns(new Dictionary<int, MagicType4Data> { [SkillId] = new() { Id = SkillId } });
        gameData.MagicType6Table.Returns(new Dictionary<int, MagicType6Data> { [SkillId] = new() { Id = SkillId } });

        var sessions = new SessionManager();
        var policy = new InterestPolicy(Options.Create(new GameServerSettings()), TimeProvider.System);
        var execution = new MagicExecutionService(
            new WorldEventFanout(sessions, policy),
            gameData,
            combat,
            status,
            movement,
            Substitute.For<IStealthService>(),
            tactics ?? Substitute.For<ICombatTactics>(),
            Substitute.For<IHealingService>(),
            Substitute.For<ISpellService>());

        return (execution, combat, status, movement);
    }
}
