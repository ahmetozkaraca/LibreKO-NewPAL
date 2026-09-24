using System.Collections.Concurrent;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public sealed class PhantomCrowd(
    SessionManager sessions,
    IWorldMovementService movement,
    IMagicPacketCoordinator magic,
    IWorldPacketCoordinator world,
    IGameDataService gameData,
    IOptions<GameServerSettings> settings,
    TimeProvider time,
    ILogger<PhantomCrowd> logger) : BackgroundService
{
    public const int HealSkill = 107705;

    private const int PhantomAccountId = 0;
    private const string NamePrefix = "Phantom";
    private const float PaceShare = 0.9f;
    private const float CastReach = 20f;
    private const double MillisecondsPerSecond = 1000.0;
    private const double CastJitterFloor = 0.5;
    private const int TargetSwitchOdds = 2;
    private const double StatusSeconds = 10;

    private sealed class Phantom(UserSession session, PhantomClient client, float anchorX, float anchorZ)
    {
        public UserSession Session { get; } = session;
        public PhantomClient Client { get; } = client;
        public float AnchorX { get; } = anchorX;
        public float AnchorZ { get; } = anchorZ;
        public float TargetX { get; set; }
        public float TargetZ { get; set; }
        public double RestUntil { get; set; }
        public double NextCastAt { get; set; }
        public bool Moving { get; set; }
    }

    private readonly ConcurrentDictionary<int, Phantom> _phantoms = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Random _random = new();
    private long _castsSent;
    private double _nextStatusAt;

    public int Count => _phantoms.Count;

    public long PacketsDelivered => _phantoms.Values.Sum(p => p.Client.PacketsSent);

    public long CastsSent => Interlocked.Read(ref _castsSent);

    public long EffectsSeen => _phantoms.Values.Sum(p => p.Client.EffectsSeen);

    public long FailsSeen => _phantoms.Values.Sum(p => p.Client.FailsSeen);

    public bool Enabled => settings.Value.Phantoms is { Enabled: true, FitsBelowNpcIds: true };

    public async Task<int> SummonAsync(UserSession anchor, int count)
    {
        if (!Enabled || count <= 0) return 0;
        var options = settings.Value.Phantoms;
        await _gate.WaitAsync();
        try
        {
            int room = Math.Min(count, options.MaxCount - _phantoms.Count);
            int made = 0;
            foreach (int id in PhantomWalker.FreeIds(options.FirstId, options.MaxCount, Taken))
            {
                if (made >= room) break;
                await SpawnAsync(anchor, id, options);
                made++;
            }
            return made;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<int> DismissAllAsync()
    {
        await _gate.WaitAsync();
        try
        {
            int removed = 0;
            foreach (int id in _phantoms.Keys.ToList())
                if (await DismissAsync(id))
                    removed++;
            return removed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public static bool IsPhantom(UserSession session) => session.Client is PhantomClient;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(MillisecondsPerSecond / settings.Value.Phantoms.MoveHz);
        using var timer = new PeriodicTimer(interval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (_phantoms.IsEmpty) continue;
                try
                {
                    await TickAsync(interval.TotalSeconds);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Phantom crowd tick failed");
                }
            }
        }
        finally
        {
            await DismissAllAsync();
        }
    }

    private bool Taken(int id) => _phantoms.ContainsKey(id) || sessions.GetByCharacterId(id) != null;

    private async Task SpawnAsync(UserSession anchor, int id, PhantomSettings options)
    {
        var client = new PhantomClient(id, gone => _ = DismissAsync(gone.CharacterId)) { AccountId = PhantomAccountId };
        var session = sessions.CreateSession(client, id, PhantomAccountId);
        session.Name = NamePrefix + id;
        session.Nation = anchor.Nation;
        session.Race = anchor.Race;
        session.Class = anchor.Class;
        session.Level = anchor.Level;
        session.Face = anchor.Face;
        session.Hair = anchor.Hair;
        session.Strength = anchor.Strength;
        session.Stamina = anchor.Stamina;
        session.Dexterity = anchor.Dexterity;
        session.Intelligence = anchor.Intelligence;
        session.Magic = anchor.Magic;
        foreach (int slot in InventoryConstants.VisualSlots)
        {
            var source = anchor.Inventory[slot];
            var target = session.Inventory[slot];
            target.ItemId = source.ItemId;
            target.Durability = source.Durability;
            target.Count = source.Count;
            target.Flag = source.Flag;
        }

        var (x, z) = PhantomWalker.PointAround(anchor.X, anchor.Z, options.Radius, _random);
        session.ZoneId = anchor.ZoneId;
        session.Room = anchor.Room;
        session.X = x;
        session.Z = z;
        session.Y = anchor.Y;
        session.RecalculateStatsWithBuffs(gameData);
        if (session.MaxHp <= 0) session.MaxHp = anchor.MaxHp;
        if (session.MaxMp <= 0) session.MaxMp = anchor.MaxMp;
        session.Hp = session.MaxHp;
        session.Mp = session.MaxMp;

        sessions.Regions.AddToRegion(session);
        _phantoms[id] = new Phantom(session, client, anchor.X, anchor.Z)
        {
            TargetX = x,
            TargetZ = z,
            NextCastAt = Now() + _random.NextDouble() * options.CastSeconds,
        };
        await world.BroadcastUserInOutAsync(session, InOutType.In);
    }

    private async Task<bool> DismissAsync(int id)
    {
        if (!_phantoms.TryRemove(id, out var phantom)) return false;
        phantom.Session.MovePending = false;
        sessions.Regions.RemoveFromRegion(phantom.Session);
        await world.BroadcastUserInOutAsync(phantom.Session, InOutType.Out);
        sessions.RemoveSession(phantom.Session);
        return true;
    }

    private async Task TickAsync(double seconds)
    {
        var options = settings.Value.Phantoms;
        float stride = settings.Value.AntiCheat.Movement.RunSpeed * PaceShare * (float)seconds;
        double now = Now();
        foreach (var phantom in _phantoms.Values)
        {
            if (phantom.Session.Hp <= 0) continue;
            await WalkAsync(phantom, options, stride, now);
            if (now >= phantom.NextCastAt)
            {
                phantom.NextCastAt = now + options.CastSeconds * (CastJitterFloor + _random.NextDouble());
                await CastAsync(phantom);
            }
        }
        if (now < _nextStatusAt) return;
        _nextStatusAt = now + StatusSeconds;
        logger.LogInformation(
            "Phantom crowd: {Count} active, {Casts} heals cast, {Effects} effect and {Fails} refusal packets delivered",
            Count, CastsSent, EffectsSeen, FailsSeen);
    }

    private async Task WalkAsync(Phantom phantom, PhantomSettings options, float stride, double now)
    {
        if (now < phantom.RestUntil) return;
        var session = phantom.Session;
        var step = PhantomWalker.Step(session.X, session.Z, phantom.TargetX, phantom.TargetZ, stride);
        byte echo = phantom.Moving ? WorldMovementService.MoveEchoMove : WorldMovementService.MoveEchoStart;
        short speed = (short)(settings.Value.AntiCheat.Movement.RunSpeed * WorldMovementService.PositionScale);
        if (step.Arrived)
        {
            echo = WorldMovementService.MoveEchoFinish;
            speed = 0;
            phantom.RestUntil = now + _random.NextDouble() * options.PauseSeconds;
            (phantom.TargetX, phantom.TargetZ) =
                PhantomWalker.PointAround(phantom.AnchorX, phantom.AnchorZ, options.Radius, _random);
        }
        phantom.Moving = !step.Arrived;
        await movement.HandleMoveAsync(phantom.Client, PhantomRequestPacketWriter.Move(
            Wire(step.X), Wire(step.Z), Wire(session.Y), speed, echo));
    }

    private async Task CastAsync(Phantom phantom)
    {
        var caster = phantom.Session;
        caster.Mp = caster.MaxMp;
        int target = caster.CharacterId;
        foreach (var other in _phantoms.Values)
        {
            if (other == phantom || other.Session.Hp <= 0) continue;
            float dx = other.Session.X - caster.X, dz = other.Session.Z - caster.Z;
            if (dx * dx + dz * dz > CastReach * CastReach) continue;
            target = other.Session.CharacterId;
            if (_random.Next(TargetSwitchOdds) == 0) break;
        }
        Interlocked.Increment(ref _castsSent);
        await magic.HandleAsync(phantom.Client,
            PhantomRequestPacketWriter.Magic(MagicProcessOpcode.Casting, HealSkill, caster.CharacterId, target));
        await magic.HandleAsync(phantom.Client,
            PhantomRequestPacketWriter.Magic(MagicProcessOpcode.Effecting, HealSkill, caster.CharacterId, target));
    }

    private static ushort Wire(float metres) => (ushort)(metres * WorldMovementService.PositionScale);

    private double Now() => time.GetTimestamp() / (double)time.TimestampFrequency;
}
