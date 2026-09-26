using System.Collections.Concurrent;
using LibreKO.Game.Protocol;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LibreKO.Game.World;

public sealed class HealingGround
{
    public required int CasterId { get; init; }
    public required int SkillId { get; init; }
    public required byte ZoneId { get; init; }
    public required float X { get; init; }
    public required float Z { get; init; }
    public required byte Radius { get; init; }
    public required short Percent { get; init; }
    public required byte Ticks { get; init; }
    public byte TicksLeft { get; set; }
    public long NextTickTicks { get; set; }
}

public interface IHealingGrounds
{
    void Open(HealingGround ground);
    bool Covers(int characterId, int casterId, short percent, long nowTicks);
}

public sealed class HealingGroundService(
    SessionManager sessionManager,
    ICombatLifecycleService combatLifecycle,
    TimeProvider time,
    ILogger<HealingGroundService> logger) : BackgroundService, IHealingGrounds
{
    public const int NoCaster = -1;

    private static readonly TimeSpan Cadence = TimeSpan.FromMilliseconds(250);
    private static readonly long TickTicks = TimeSpan.FromSeconds(Mending.TickSeconds).Ticks;

    private readonly ConcurrentDictionary<int, HealingGround> _grounds = new();
    private readonly ConcurrentDictionary<int, GroundMend> _mended = new();

    private readonly record struct GroundMend(int CasterId, short Percent, long UntilTicks);

    public void Open(HealingGround ground)
    {
        ground.TicksLeft = ground.Ticks;
        _grounds[ground.CasterId] = ground;
    }

    public bool Covers(int characterId, int casterId, short percent, long nowTicks) =>
        _mended.TryGetValue(characterId, out var mend)
        && mend.CasterId != casterId
        && nowTicks < mend.UntilTicks
        && mend.Percent >= percent;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Cadence, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessTickAsync(time.GetUtcNow().UtcTicks);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error in healing ground tick");
            }
        }
    }

    public async Task ProcessTickAsync(long nowTicks)
    {
        foreach (var ground in _grounds.Values)
        {
            if (nowTicks < ground.NextTickTicks)
                continue;

            if (sessionManager.GetByCharacterId(ground.CasterId) is not { } caster)
            {
                _grounds.TryRemove(new KeyValuePair<int, HealingGround>(ground.CasterId, ground));
                continue;
            }

            ground.NextTickTicks += TickTicks;
            ground.TicksLeft--;
            foreach (var member in Members(caster, ground))
                await MendAsync(member, ground, nowTicks);

            if (ground.TicksLeft == 0)
                _grounds.TryRemove(new KeyValuePair<int, HealingGround>(ground.CasterId, ground));
        }

        foreach (var (characterId, mend) in _mended)
        {
            if (nowTicks >= mend.UntilTicks)
                _mended.TryRemove(new KeyValuePair<int, GroundMend>(characterId, mend));
        }
    }

    private List<UserSession> Members(UserSession caster, HealingGround ground)
    {
        List<UserSession> members = [caster];
        if (caster.IsInParty && sessionManager.Parties.GetParty(caster.PartyIndex) is { } party)
        {
            foreach (var memberId in party.MemberIds)
            {
                if (memberId != PartyGroup.NoMember && memberId != caster.CharacterId
                    && sessionManager.GetByCharacterId(memberId) is { } member
                    && PvpRules.SharesPartyWith(caster, member))
                    members.Add(member);
            }
        }

        var reachSq = (float)ground.Radius * ground.Radius;
        return members
            .Where(member => member.Hp > 0
                && member.ZoneId == ground.ZoneId
                && Reach.DistanceSquared(member.X, member.Z, ground.X, ground.Z) <= reachSq)
            .ToList();
    }

    private async Task MendAsync(UserSession member, HealingGround ground, long nowTicks)
    {
        var healed = member.WithLock(target =>
        {
            if (target.Hp <= 0
                || Covers(target.CharacterId, ground.CasterId, ground.Percent, nowTicks)
                || target.ActiveOverTimeEffects.Values.Any(effect =>
                    effect.Slot == HealSlot.Area && effect.Percent >= ground.Percent && effect.TickCount < effect.TickLimit))
                return 0;

            Mending.DropWeaker(target, HealSlot.Area);
            _mended[target.CharacterId] = new GroundMend(ground.CasterId, ground.Percent, nowTicks + TickTicks);
            return target.Heal(target.Mended(Mending.PerTick(target.MaxHp, ground.Percent, ground.Ticks)));
        });

        if (healed > 0)
            await combatLifecycle.SendHpChangeAsync(member);
    }
}
