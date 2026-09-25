using System.Collections.Concurrent;
using System.Diagnostics;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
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
    IPlayStyleService playStyles,
    IOptions<GameServerSettings> settings,
    TimeProvider time,
    PacketSendPump pump,
    ILogger<PhantomCrowd> logger) : BackgroundService
{
    public const int HealSkill = 107705;

    private const int PhantomAccountId = 0;
    private const int HeadlessAnchorId = 0;
    private const string NamePrefix = "Phantom";
    private const float PaceShare = 0.9f;
    private const float CastReach = 20f;
    private const double MillisecondsPerSecond = 1000.0;
    private const double CastJitterFloor = 0.5;
    private const int TargetSwitchOdds = 2;
    private const double StatusSeconds = 10;
    private const double ReleaseSlackSeconds = 0.05;
    private const double TenthsPerSecond = 10.0;
    private const int BytesPerKilobyte = 1024;
    private const double PercentScale = 100.0;
    private const int OpcodeCount = byte.MaxValue + 1;
    private const int ReportedOpcodes = 6;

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
        public int NextSkill { get; set; }
        public PendingRelease? Release { get; set; }
        public Dictionary<int, double> ReadyAt { get; } = [];
    }

    private sealed record PendingRelease(MagicData Skill, int TargetId, int CentreX, int CentreZ, double At);

    private readonly ConcurrentDictionary<int, Phantom> _phantoms = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _castsSent;
    private double _nextStatusAt;
    private long _statusPackets;
    private long _statusBytes;
    private TimeSpan _statusCpu;
    private double _statusAt;
    private IReadOnlyList<MagicData> _skills = [];
    private long[] _statusOpcodeBytes = new long[OpcodeCount];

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
            if (made > 0 && _phantoms.Values.FirstOrDefault() is { } sample)
                _skills = PickSkills(sample.Session, options);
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
            await SummonHeadlessAsync(stoppingToken);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (_phantoms.IsEmpty) continue;
                try
                {
                    await TickAsync(interval.TotalSeconds, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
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

    private async Task SummonHeadlessAsync(CancellationToken stoppingToken)
    {
        var headless = settings.Value.Phantoms.Headless;
        if (!Enabled || headless.Count <= HeadlessCrowdSettings.NoCrowd)
            return;

        await Task.Delay(TimeSpan.FromSeconds(headless.DelaySeconds), time, stoppingToken);
        var anchor = new UserSession(
            new PhantomClient(HeadlessAnchorId, PhantomTransport.Counted, pump: null, _ => { }), HeadlessAnchorId, PhantomAccountId)
        {
            Name = NamePrefix,
            ZoneId = headless.Zone,
            X = headless.X,
            Z = headless.Z,
            Nation = (AccountNation)headless.Nation,
            Race = headless.Race,
            Class = headless.Class,
            Level = headless.Level,
            Strength = headless.Stat,
            Stamina = headless.Stat,
            Dexterity = headless.Stat,
            Intelligence = headless.Stat,
            Magic = headless.Stat,
        };
        anchor.Inventory[InventoryConstants.RightHand].ItemId = headless.RightHand;
        anchor.RecalculateStatsWithBuffs(gameData);
        var made = await SummonAsync(anchor, headless.Count);
        logger.LogInformation("Headless phantom crowd: {Made} phantoms in zone {Zone} at ({X}, {Z})",
            made, headless.Zone, headless.X, headless.Z);
    }

    private bool Taken(int id) => _phantoms.ContainsKey(id) || sessions.GetByCharacterId(id) != null;

    private async Task SpawnAsync(UserSession anchor, int id, PhantomSettings options)
    {
        var client = new PhantomClient(id, options.Transport, pump, gone => _ = DismissAsync(gone.CharacterId))
        {
            AccountId = PhantomAccountId,
        };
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
        anchor.SkillPoints.CopyTo(session.SkillPoints, 0);
        foreach (int slot in InventoryConstants.VisualSlots)
        {
            var source = anchor.Inventory[slot];
            var target = session.Inventory[slot];
            target.ItemId = source.ItemId;
            target.Durability = source.Durability;
            target.Count = source.Count;
            target.Flag = source.Flag;
        }

        var (x, z) = PhantomWalker.PointAround(anchor.X, anchor.Z, options.Radius, Random.Shared);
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
        if (options.ViewerCap > PhantomSettings.NoViewing)
        {
            session.Interest.AnnouncedCap = options.ViewerCap;
            session.Interest.AcceptsMoveBatch = true;
            session.Interest.AcceptsEffectBatch = true;
        }

        sessions.Regions.AddToRegion(session);
        _phantoms[id] = new Phantom(session, client, anchor.X, anchor.Z)
        {
            TargetX = x,
            TargetZ = z,
            NextCastAt = Now() + Random.Shared.NextDouble() * options.CastSeconds,
        };
        await world.BroadcastUserInOutAsync(session, InOutType.In);
        if (options.ViewerCap > PhantomSettings.NoViewing)
            await world.SendRegionUserListAsync(session);
    }

    private async Task<bool> DismissAsync(int id)
    {
        if (!_phantoms.TryRemove(id, out var phantom)) return false;
        phantom.Session.Interest.SettleMove();
        sessions.Regions.RemoveFromRegion(phantom.Session);
        await world.BroadcastUserInOutAsync(phantom.Session, InOutType.Out);
        sessions.RemoveSession(phantom.Session);
        return true;
    }

    private List<MagicData> PickSkills(UserSession sample, PhantomSettings options)
    {
        var picked = PhantomSkills.Pick(gameData.MagicTable.Values, skill => MayCast(sample, skill), options.SkillMix);
        if (picked.Count == 0 && gameData.GetMagic(HealSkill) is { } heal)
            picked.Add(heal);
        logger.LogInformation("Phantoms cast {Skills}", string.Join(", ", picked.Select(skill => $"{skill.Id} {skill.EnName}")));
        return picked;
    }

    private bool MayCast(UserSession session, MagicData skill) => playStyles.Enabled
        ? playStyles.Access(session, skill) == MagicAccess.Granted && playStyles.IsLearned(session, skill)
        : MagicSkillRequirement.AccessFor(skill, session.Class) == MagicAccess.Granted
            && MagicSkillRequirement.IsMet(skill, session.Level, session.SkillPoints);

    private async Task TickAsync(double seconds, CancellationToken stoppingToken)
    {
        var options = settings.Value.Phantoms;
        float stride = settings.Value.AntiCheat.Movement.RunSpeed * PaceShare * (float)seconds;
        double now = Now();
        var crowd = _phantoms.Values.ToArray();
        await Parallel.ForEachAsync(crowd, stoppingToken, async (phantom, _) =>
        {
            if (phantom.Session.Hp <= 0) return;
            await WalkAsync(phantom, options, stride, now);
            await CastAsync(phantom, crowd, options, now);
        });
        if (now < _nextStatusAt) return;
        _nextStatusAt = now + StatusSeconds;
        ReportStatus(now);
    }

    private void ReportStatus(double now)
    {
        var packets = PacketsDelivered;
        var bytes = _phantoms.Values.Sum(p => p.Client.BytesSent);
        var opcodeBytes = new long[OpcodeCount];
        foreach (var phantom in _phantoms.Values)
            phantom.Client.AddBytesByOpcode(opcodeBytes);
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var elapsed = now - _statusAt;
        var count = Math.Max(1, Count);
        if (_statusAt > 0 && elapsed > 0)
        {
            logger.LogInformation(
                "Phantom crowd: {Count} active, {Casts} casts, {Effects} effects and {Fails} refusals delivered; "
                + "per phantom {PacketRate:F0} packets/s {ByteRate:F1} KB/s; server CPU {Cpu:F0}% of {Cores} cores; {Overflows} queue overflows",
                Count, CastsSent, EffectsSeen, FailsSeen,
                (packets - _statusPackets) / elapsed / count,
                (bytes - _statusBytes) / elapsed / count / BytesPerKilobyte,
                (cpu - _statusCpu).TotalSeconds / elapsed / Environment.ProcessorCount * PercentScale,
                Environment.ProcessorCount,
                _phantoms.Values.Sum(p => p.Client.Overflows));
            logger.LogInformation("Phantom crowd traffic per phantom: {Opcodes}", string.Join(", ", Enumerable.Range(0, OpcodeCount)
                .OrderByDescending(opcode => opcodeBytes[opcode] - _statusOpcodeBytes[opcode])
                .Take(ReportedOpcodes)
                .Select(opcode => $"{(GameOpcodes)opcode} {(opcodeBytes[opcode] - _statusOpcodeBytes[opcode]) / elapsed / count / BytesPerKilobyte:F1} KB/s")));
        }

        _statusOpcodeBytes = opcodeBytes;

        _statusAt = now;
        _statusPackets = packets;
        _statusBytes = bytes;
        _statusCpu = cpu;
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
            phantom.RestUntil = now + Random.Shared.NextDouble() * options.PauseSeconds;
            (phantom.TargetX, phantom.TargetZ) =
                PhantomWalker.PointAround(phantom.AnchorX, phantom.AnchorZ, options.Radius, Random.Shared);
        }
        phantom.Moving = !step.Arrived;
        await movement.HandleMoveAsync(phantom.Client, PhantomRequestPacketWriter.Move(
            Wire(step.X), Wire(step.Z), Wire(session.Y), speed, echo));
    }

    private async Task CastAsync(Phantom phantom, Phantom[] crowd, PhantomSettings options, double now)
    {
        var caster = phantom.Session;
        if (phantom.Release is { } release)
        {
            if (now < release.At) return;
            phantom.Release = null;
            await magic.HandleAsync(phantom.Client, PhantomRequestPacketWriter.Magic(
                MagicProcessOpcode.Effecting, release.Skill.Id, caster.CharacterId, release.TargetId, release.CentreX, release.CentreZ));
            return;
        }

        if (now < phantom.NextCastAt || NextReadySkill(phantom, now) is not { } skill) return;
        phantom.NextCastAt = now + options.CastSeconds * (CastJitterFloor + Random.Shared.NextDouble());
        phantom.ReadyAt[skill.Id] = now + skill.ReCastTime / TenthsPerSecond;
        caster.Mp = caster.MaxMp;

        var area = PhantomSkills.IsArea(skill);
        var targetId = area ? MagicTargetingService.AreaTargetId : PickTarget(phantom, crowd);
        var centreX = area ? (int)caster.X : 0;
        var centreZ = area ? (int)caster.Z : 0;
        Interlocked.Increment(ref _castsSent);
        await magic.HandleAsync(phantom.Client, PhantomRequestPacketWriter.Magic(
            MagicProcessOpcode.Casting, skill.Id, caster.CharacterId, targetId, centreX, centreZ));
        phantom.Release = new PendingRelease(
            skill, targetId, centreX, centreZ, now + skill.CastTimeMs / MillisecondsPerSecond + ReleaseSlackSeconds);
    }

    private MagicData? NextReadySkill(Phantom phantom, double now)
    {
        var skills = _skills;
        for (var tried = 0; tried < skills.Count; tried++)
        {
            var skill = skills[phantom.NextSkill++ % skills.Count];
            if (!phantom.ReadyAt.TryGetValue(skill.Id, out var readyAt) || now >= readyAt)
                return skill;
        }

        return null;
    }

    private static int PickTarget(Phantom phantom, Phantom[] crowd)
    {
        var caster = phantom.Session;
        int target = caster.CharacterId;
        var start = Random.Shared.Next(crowd.Length);
        for (var offset = 0; offset < crowd.Length; offset++)
        {
            var other = crowd[(start + offset) % crowd.Length];
            if (other == phantom || other.Session.Hp <= 0) continue;
            float dx = other.Session.X - caster.X, dz = other.Session.Z - caster.Z;
            if (dx * dx + dz * dz > CastReach * CastReach) continue;
            target = other.Session.CharacterId;
            if (Random.Shared.Next(TargetSwitchOdds) == 0) break;
        }
        return target;
    }

    private static ushort Wire(float metres) => (ushort)(metres * WorldMovementService.PositionScale);

    private double Now() => time.GetTimestamp() / (double)time.TimestampFrequency;
}
