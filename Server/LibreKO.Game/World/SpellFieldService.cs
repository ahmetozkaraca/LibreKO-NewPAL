using System.Collections.Concurrent;
using LibreKO.Common.Domain.Services;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public sealed class SpellField
{
    public required int CasterId { get; init; }
    public required int SkillId { get; init; }
    public required ushort Room { get; init; }
    public required byte ZoneId { get; init; }
    public required float X { get; init; }
    public required float Z { get; init; }
    public required CatalogField Shape { get; init; }
    public required long StartTicks { get; init; }
    public required long EndTicks { get; init; }
}

public interface ISpellFields
{
    void Open(SpellField field);
}

public sealed class SpellFieldService(
    SessionManager sessionManager,
    IGameDataService gameData,
    ICombatLifecycleService combatLifecycle,
    IMagicStatusEffectService statusEffects,
    ICrowdControlService crowdControl,
    IOptions<GameServerSettings> settings,
    TimeProvider time,
    ILogger<SpellFieldService> logger) : BackgroundService, ISpellFields
{
    private const int WholePercent = 100;
    private const int CurseDataSlots = 7;

    private static readonly long RefreshTicks = TimeSpan.TicksPerSecond;

    private readonly ConcurrentDictionary<(int CasterId, bool Burns), SpellField> _fields = new();
    private readonly ConcurrentDictionary<(int SkillId, int CasterId, int TargetId, bool Npc), long> _afflicted = new();

    private SpellSettings Spells => settings.Value.PlayStyles.Spells;

    public void Open(SpellField field) => _fields[(field.CasterId, field.Shape.Burns)] = field;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / Math.Max(1, Spells.FieldTicksPerSecond)), time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessTickAsync(time.GetUtcNow().UtcTicks);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error in spell field tick");
            }
        }
    }

    public async Task ProcessTickAsync(long nowTicks)
    {
        var burningPlayers = new Dictionary<int, Burn<UserSession>>();
        var burningNpcs = new Dictionary<int, Burn<NpcInstance>>();

        foreach (var (key, field) in _fields)
        {
            if (nowTicks >= field.EndTicks || sessionManager.GetByCharacterId(field.CasterId) is not { } caster)
            {
                _fields.TryRemove(new KeyValuePair<(int, bool), SpellField>(key, field));
                continue;
            }

            if (nowTicks < field.StartTicks)
                continue;

            var strength = (long)field.Shape.Tick * caster.Stats.TotalHit;
            foreach (var player in PlayersIn(caster, field))
            {
                if (!field.Shape.Burns)
                    await AfflictAsync(caster, field, player, nowTicks);
                else if (!burningPlayers.TryGetValue(player.CharacterId, out var held) || held.Strength < strength)
                    burningPlayers[player.CharacterId] = new Burn<UserSession>(caster, field, player, strength);
            }

            foreach (var npc in NpcsIn(caster, field))
            {
                if (!field.Shape.Burns)
                    await AfflictAsync(caster, field, npc, nowTicks);
                else if (!burningNpcs.TryGetValue(npc.UniqueId, out var held) || held.Strength < strength)
                    burningNpcs[npc.UniqueId] = new Burn<NpcInstance>(caster, field, npc, strength);
            }
        }

        foreach (var burn in burningPlayers.Values)
        {
            var damage = SpellDamage.Against(
                burn.Caster, burn.Target, burn.Field.Shape.Tick, burn.Field.Shape.Element, withGear: false, gameData)
                * Spells.FieldPlayerPercent / WholePercent;
            await SpellDamage.HurtAsync(burn.Caster, burn.Target, damage, combatLifecycle, nowTicks);
        }

        foreach (var burn in burningNpcs.Values)
        {
            var damage = SpellDamage.Against(
                burn.Caster, burn.Target, burn.Field.Shape.Tick, burn.Field.Shape.Element, withGear: false, gameData);
            await SpellDamage.HurtAsync(burn.Caster, burn.Target, damage, combatLifecycle, sessionManager);
        }

        foreach (var (key, until) in _afflicted)
        {
            if (nowTicks >= until && !_fields.Values.Any(field => field.SkillId == key.SkillId && field.CasterId == key.CasterId))
                _afflicted.TryRemove(new KeyValuePair<(int, int, int, bool), long>(key, until));
        }
    }

    private readonly record struct Burn<T>(UserSession Caster, SpellField Field, T Target, long Strength);

    private async Task AfflictAsync(UserSession caster, SpellField field, UserSession player, long nowTicks)
    {
        if (!TryClaim(field, player.CharacterId, npc: false, nowTicks))
            return;

        await statusEffects.AfflictAsync(caster, player, field.SkillId, Lingers(field.Shape.Curse!));
    }

    private async Task AfflictAsync(UserSession caster, SpellField field, NpcInstance npc, long nowTicks)
    {
        if (!TryClaim(field, npc.UniqueId, npc: true, nowTicks)
            || !gameData.MagicType4Table.TryGetValue(field.SkillId, out var row))
            return;

        await crowdControl.CurseNpcAsync(caster, field.SkillId, npc, row, new int[CurseDataSlots]);
    }

    private bool TryClaim(SpellField field, int targetId, bool npc, long nowTicks)
    {
        var key = (field.SkillId, field.CasterId, targetId, npc);
        if (_afflicted.TryGetValue(key, out var next) && nowTicks < next)
            return false;

        _afflicted[key] = Lingers(field.Shape.Curse!) ? nowTicks + RefreshTicks : field.EndTicks;
        return true;
    }

    private static bool Lingers(CatalogCurse curse) =>
        curse.Kind is not (CatalogCurseKind.Stun or CatalogCurseKind.Root or CatalogCurseKind.Silence);

    private IEnumerable<UserSession> PlayersIn(UserSession caster, SpellField field)
    {
        var reachSq = (float)field.Shape.Radius * field.Shape.Radius;
        return sessionManager.Regions
            .GetNearbyUsersAt(field.Room, field.ZoneId, RegionOf(field.X), RegionOf(field.Z), caster.CharacterId)
            .Where(player => player.Hp > 0
                && Reach.DistanceSquared(player.X, player.Z, field.X, field.Z) <= reachSq
                && PvpRules.CanAttackPlayer(caster, player))
            .ToList();
    }

    private IEnumerable<NpcInstance> NpcsIn(UserSession caster, SpellField field)
    {
        var reachSq = (float)field.Shape.Radius * field.Shape.Radius;
        return sessionManager.Regions
            .GetNearbyNpcsAt(field.Room, field.ZoneId, RegionOf(field.X), RegionOf(field.Z))
            .Where(npc => npc.IsAlive
                && npc.ZoneId == field.ZoneId
                && Reach.DistanceSquared(npc.X, npc.Z, field.X, field.Z) <= reachSq
                && NpcHostility.IsAttackableBy(npc, caster))
            .ToList();
    }

    private static int RegionOf(float coordinate) => (int)(coordinate / RegionManager.RegionSize);
}
