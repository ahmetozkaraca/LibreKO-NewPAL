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

public sealed record PhantomRotation(string Name, IReadOnlyList<MagicData> Skills);

public sealed record PhantomCrowdStatus(
    int Count,
    double CastsPerSecond,
    double PacketsPerPhantom,
    double KilobytesPerPhantom,
    double CpuPercent,
    int Cores,
    long Overflows);

public sealed class PhantomCrowd(
    SessionManager sessions,
    IWorldMovementService movement,
    IMagicPacketCoordinator magic,
    IMagicTargetingService targeting,
    IWorldPacketCoordinator world,
    IGameDataService gameData,
    IPlayStyleService playStyles,
    IOptions<GameServerSettings> settings,
    TimeProvider time,
    PacketSendPump pump,
    ILogger<PhantomCrowd> logger) : BackgroundService
{
    public const int HealSkill = 107705;
    public const string CustomRotation = "custom";
    public const double StatusSeconds = 10;

    private const int PhantomAccountId = 0;
    private const int HeadlessAnchorId = 0;
    private const string NamePrefix = "Phantom";
    private const float PaceShare = 0.9f;
    private const double MillisecondsPerSecond = 1000.0;
    private const double CastJitterFloor = 0.5;
    private const int TargetSwitchOdds = 2;
    private const double ReleaseSlackSeconds = 0.05;
    private const double FlightSeconds = 0.4;
    private const double TenthsPerSecond = 10.0;
    private const int BytesPerKilobyte = 1024;
    private const double PercentScale = 100.0;
    private const int OpcodeCount = byte.MaxValue + 1;
    private const int ReportedOpcodes = 6;
    private const int NoCentre = 0;
    private const short NoEffect = 0;
    private const byte NoRace = 0;
    private const int Sides = 2;
    private const int HomeSide = 0;

    private readonly record struct PhantomLook(AccountNation Nation, short Class, byte Race);

    private sealed class Phantom(UserSession session, PhantomClient client, PhantomLook home, float anchorX, float anchorZ)
    {
        public UserSession Session { get; } = session;
        public PhantomClient Client { get; } = client;
        public PhantomLook Home { get; } = home;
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

    private sealed record PhantomShot(MagicData Skill, int TargetId, int CentreX, int CentreZ);

    private sealed record PendingRelease(PhantomShot Shot, double At, bool Flies);

    private readonly record struct CastCue(IReadOnlyList<MagicData>? Wave, bool Beat);

    private readonly ConcurrentDictionary<int, Phantom> _phantoms = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _castsSent;
    private double _nextStatusAt;
    private long _statusPackets;
    private long _statusBytes;
    private long _statusCasts;
    private TimeSpan _statusCpu;
    private double _statusAt;
    private long[] _statusOpcodeBytes = new long[OpcodeCount];
    private PhantomRotation _rotation = new(PhantomSkills.NameOf(PhantomPreset.Auto), []);
    private IReadOnlyList<MagicData>? _wave;
    private double _castSeconds = settings.Value.Phantoms.CastSeconds;
    private double _nextBeatAt;
    private volatile bool _sync;
    private volatile bool _hold;
    private volatile bool _war;

    public int Count => _phantoms.Count;

    public long PacketsDelivered => _phantoms.Values.Sum(p => p.Client.PacketsSent);

    public long CastsSent => Interlocked.Read(ref _castsSent);

    public long EffectsSeen => _phantoms.Values.Sum(p => p.Client.EffectsSeen);

    public long FailsSeen => _phantoms.Values.Sum(p => p.Client.FailsSeen);

    public bool Enabled => settings.Value.Phantoms is { Enabled: true, FitsBelowNpcIds: true };

    public PhantomRotation Rotation => Volatile.Read(ref _rotation);

    public double CastSeconds => _castSeconds;

    public bool Synced => _sync;

    public bool AtWar => _war;

    public bool Holding
    {
        get => _hold;
        set => _hold = value;
    }

    public PhantomCrowdStatus? Status { get; private set; }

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
                var (x, z) = PhantomWalker.PointAround(anchor.X, anchor.Z, options.Radius, Random.Shared);
                await SpawnAsync(anchor, LookOf(anchor), id, options, anchor.X, anchor.Z, x, z);
                made++;
            }
            if (made > 0 && Rotation.Name == PhantomSkills.NameOf(PhantomPreset.Auto))
                Use(Rotation.Name, AutoSkills(anchor));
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

    public IReadOnlyList<MagicData> PresetSkills(PhantomPreset preset, UserSession anchor) => preset == PhantomPreset.Auto
        ? AutoSkills(anchor)
        : PhantomSkills.Preset(preset, gameData.MagicTable.Values, settings.Value.Player.AllowsClass);

    public int Wieldable(IEnumerable<MagicData> skills, UserSession anchor)
    {
        var sample = _phantoms.Values.FirstOrDefault()?.Session ?? anchor;
        return skills.Count(skill => MagicWeaponRequirement.IsMet(skill, sample, gameData));
    }

    public int QueueWave(IReadOnlyList<MagicData> skills)
    {
        if (_phantoms.IsEmpty || skills.Count == 0) return 0;
        Volatile.Write(ref _wave, skills);
        return _phantoms.Count;
    }

    public double SetCastSeconds(double seconds)
    {
        var applied = Math.Clamp(seconds, PhantomSettings.MinCastSeconds, PhantomSettings.MaxCastSeconds);
        _castSeconds = applied;
        var now = Now();
        _nextBeatAt = Math.Min(_nextBeatAt, now + applied);
        foreach (var phantom in _phantoms.Values)
            phantom.NextCastAt = Math.Min(phantom.NextCastAt, now + Random.Shared.NextDouble() * applied);
        return applied;
    }

    public void SetSync(bool on)
    {
        _sync = on;
        var now = Now();
        _nextBeatAt = now;
        if (on) return;
        foreach (var phantom in _phantoms.Values)
            phantom.NextCastAt = now + Random.Shared.NextDouble() * _castSeconds;
    }

    public async Task<int> SetWarAsync(bool on)
    {
        await _gate.WaitAsync();
        try
        {
            _war = on;
            var options = settings.Value.Phantoms;
            int turned = 0;
            foreach (var phantom in _phantoms.Values.OrderBy(phantom => phantom.Session.CharacterId))
            {
                var side = SideFor(phantom.Session.CharacterId, phantom.Home, options);
                if (phantom.Session.Nation == side.Nation) continue;
                await world.BroadcastUserInOutAsync(phantom.Session, InOutType.Out);
                Wear(phantom.Session, side);
                await world.BroadcastUserInOutAsync(phantom.Session, InOutType.In);
                turned++;
            }
            return turned;
        }
        finally
        {
            _gate.Release();
        }
    }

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

    internal async Task TickAsync(double seconds, CancellationToken stoppingToken)
    {
        var options = settings.Value.Phantoms;
        float stride = settings.Value.AntiCheat.Movement.RunSpeed * PaceShare * (float)seconds;
        double now = Now();
        if (_war)
            await KeepAliveAsync(options);
        var crowd = _phantoms.Values.ToArray();
        var cue = new CastCue(Interlocked.Exchange(ref _wave, null), Beat(now));
        await Parallel.ForEachAsync(Enumerable.Range(0, crowd.Length), stoppingToken, async (index, _) =>
        {
            var phantom = crowd[index];
            if (phantom.Session.Hp <= 0) return;
            await WalkAsync(phantom, options, stride, now);
            await CastAsync(phantom, index, crowd, cue, now);
        });
        if (now < _nextStatusAt) return;
        _nextStatusAt = now + StatusSeconds;
        ReportStatus(now);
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

    private async Task SpawnAsync(
        UserSession look, PhantomLook home, int id, PhantomSettings options, float anchorX, float anchorZ, float x, float z)
    {
        var client = new PhantomClient(id, options.Transport, pump, gone => _ = DismissAsync(gone.CharacterId))
        {
            AccountId = PhantomAccountId,
        };
        var session = sessions.CreateSession(client, id, PhantomAccountId);
        session.Name = NamePrefix + id;
        Wear(session, SideFor(id, home, options));
        session.Level = look.Level;
        session.Face = look.Face;
        session.Hair = look.Hair;
        session.Strength = look.Strength;
        session.Stamina = look.Stamina;
        session.Dexterity = look.Dexterity;
        session.Intelligence = look.Intelligence;
        session.Magic = look.Magic;
        look.SkillPoints.CopyTo(session.SkillPoints, 0);
        foreach (int slot in InventoryConstants.VisualSlots)
        {
            var source = look.Inventory[slot];
            var target = session.Inventory[slot];
            target.ItemId = source.ItemId;
            target.Durability = source.Durability;
            target.Count = source.Count;
            target.Flag = source.Flag;
        }

        session.ZoneId = look.ZoneId;
        session.Room = look.Room;
        session.X = x;
        session.Z = z;
        session.Y = look.Y;
        session.RecalculateStatsWithBuffs(gameData);
        if (session.MaxHp <= 0) session.MaxHp = look.MaxHp;
        if (session.MaxMp <= 0) session.MaxMp = look.MaxMp;
        session.Hp = session.MaxHp;
        session.Mp = session.MaxMp;
        if (options.ViewerCap > PhantomSettings.NoViewing)
        {
            session.Interest.AnnouncedCap = options.ViewerCap;
            session.Interest.AcceptsMoveBatch = true;
            session.Interest.AcceptsEffectBatch = true;
        }

        sessions.Regions.AddToRegion(session);
        _phantoms[id] = new Phantom(session, client, home, anchorX, anchorZ)
        {
            TargetX = x,
            TargetZ = z,
            NextCastAt = Now() + Random.Shared.NextDouble() * _castSeconds,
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

    private async Task KeepAliveAsync(PhantomSettings options)
    {
        foreach (var phantom in _phantoms.Values)
        {
            if (phantom.Session.Hp > 0)
                phantom.Session.Heal(phantom.Session.MaxHp);
            else
                await ReviveAsync(phantom, options);
        }
    }

    private async Task ReviveAsync(Phantom fallen, PhantomSettings options)
    {
        await _gate.WaitAsync();
        try
        {
            var id = fallen.Session.CharacterId;
            if (fallen.Session.Hp > 0 || !_phantoms.TryGetValue(id, out var current) || current != fallen
                || !await DismissAsync(id))
                return;

            await SpawnAsync(
                fallen.Session, fallen.Home, id, options, fallen.AnchorX, fallen.AnchorZ, fallen.Session.X, fallen.Session.Z);
        }
        finally
        {
            _gate.Release();
        }
    }

    private PhantomLook SideFor(int id, PhantomLook home, PhantomSettings options) =>
        _war && (id - options.FirstId) % Sides != HomeSide ? Opposite(home) : home;

    private static PhantomLook Opposite(PhantomLook home)
    {
        var nation = home.Nation == AccountNation.Karus ? AccountNation.ElMorad : AccountNation.Karus;
        var classId = ClassIdHelper.ForNation(home.Class, nation);
        var race = ClanNtsService.GetCntsNewRace((ushort)classId, nation);
        return new PhantomLook(nation, classId, race == NoRace ? home.Race : race);
    }

    private static PhantomLook LookOf(UserSession session) => new(session.Nation, session.Class, session.Race);

    private static void Wear(UserSession session, PhantomLook look)
    {
        session.Nation = look.Nation;
        session.Class = look.Class;
        session.Race = look.Race;
    }

    public PhantomRotation Use(string name, IReadOnlyList<MagicData> skills)
    {
        var rotation = new PhantomRotation(name, skills);
        Volatile.Write(ref _rotation, rotation);
        logger.LogInformation("Phantoms cast {Rotation}: {Skills}", name, string.Join(", ", skills.Select(skill => skill.Id)));
        return rotation;
    }

    private List<MagicData> AutoSkills(UserSession sample)
    {
        var picked = PhantomSkills.Pick(
            gameData.MagicTable.Values, skill => MayCast(sample, skill), settings.Value.Phantoms.SkillMix);
        if (picked.Count == 0 && gameData.GetMagic(HealSkill) is { } heal)
            picked.Add(heal);
        return picked;
    }

    private bool MayCast(UserSession session, MagicData skill) => playStyles.Enabled
        ? playStyles.Access(session, skill) == MagicAccess.Granted && playStyles.IsLearned(session, skill)
        : MagicSkillRequirement.AccessFor(skill, session.Class) == MagicAccess.Granted
            && MagicSkillRequirement.IsMet(skill, session.Level, session.SkillPoints);

    private bool Beat(double now)
    {
        if (!_sync || _hold || now < _nextBeatAt) return false;
        _nextBeatAt = now + _castSeconds;
        return true;
    }

    private void ReportStatus(double now)
    {
        var packets = PacketsDelivered;
        var bytes = _phantoms.Values.Sum(p => p.Client.BytesSent);
        var casts = CastsSent;
        var opcodeBytes = new long[OpcodeCount];
        foreach (var phantom in _phantoms.Values)
            phantom.Client.AddBytesByOpcode(opcodeBytes);
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var elapsed = now - _statusAt;
        var count = Math.Max(1, Count);
        if (_statusAt > 0 && elapsed > 0)
        {
            var status = new PhantomCrowdStatus(
                Count,
                (casts - _statusCasts) / elapsed,
                (packets - _statusPackets) / elapsed / count,
                (bytes - _statusBytes) / elapsed / count / BytesPerKilobyte,
                (cpu - _statusCpu).TotalSeconds / elapsed / Environment.ProcessorCount * PercentScale,
                Environment.ProcessorCount,
                _phantoms.Values.Sum(p => p.Client.Overflows));
            Status = status;
            logger.LogInformation(
                "Phantom crowd: {Count} active, {Casts} casts ({CastRate:F1}/s), {Effects} effects and {Fails} refusals delivered; "
                + "per phantom {PacketRate:F0} packets/s {ByteRate:F1} KB/s; server CPU {Cpu:F0}% of {Cores} cores; {Overflows} queue overflows",
                status.Count, casts, status.CastsPerSecond, EffectsSeen, FailsSeen,
                status.PacketsPerPhantom, status.KilobytesPerPhantom, status.CpuPercent, status.Cores, status.Overflows);
            logger.LogInformation("Phantom crowd traffic per phantom: {Opcodes}", string.Join(", ", Enumerable.Range(0, OpcodeCount)
                .OrderByDescending(opcode => opcodeBytes[opcode] - _statusOpcodeBytes[opcode])
                .Take(ReportedOpcodes)
                .Select(opcode => $"{(GameOpcodes)opcode} {(opcodeBytes[opcode] - _statusOpcodeBytes[opcode]) / elapsed / count / BytesPerKilobyte:F1} KB/s")));
        }

        _statusOpcodeBytes = opcodeBytes;

        _statusAt = now;
        _statusPackets = packets;
        _statusBytes = bytes;
        _statusCasts = casts;
        _statusCpu = cpu;
    }

    private async Task WalkAsync(Phantom phantom, PhantomSettings options, float stride, double now)
    {
        if (now < phantom.RestUntil) return;
        var session = phantom.Session;
        float pace = PhantomWalker.Pace(session.SpeedAmount);
        if (pace <= 0f) return;
        var step = PhantomWalker.Step(session.X, session.Z, phantom.TargetX, phantom.TargetZ, stride * pace);
        byte echo = phantom.Moving ? WorldMovementService.MoveEchoMove : WorldMovementService.MoveEchoStart;
        short speed = (short)(settings.Value.AntiCheat.Movement.RunSpeed * pace * WorldMovementService.PositionScale);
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

    private async Task CastAsync(Phantom phantom, int index, Phantom[] crowd, CastCue cue, double now)
    {
        if (cue.Wave is { } wave)
        {
            await AbortAsync(phantom);
            if (WaveShot(phantom, index, wave, crowd) is { } waveShot)
                await StartCastAsync(phantom, waveShot, now);
            return;
        }

        if (phantom.Release is { } release)
        {
            await ReleaseAsync(phantom, release, now);
            return;
        }

        if (_hold || !(_sync ? cue.Beat : now >= phantom.NextCastAt)) return;
        phantom.NextCastAt = now + _castSeconds * (CastJitterFloor + Random.Shared.NextDouble());
        if (NextReadyShot(phantom, crowd, now) is not { } shot) return;
        phantom.ReadyAt[shot.Skill.Id] = now + shot.Skill.ReCastTime / TenthsPerSecond;
        await StartCastAsync(phantom, shot, now);
    }

    private async Task StartCastAsync(Phantom phantom, PhantomShot shot, double now)
    {
        var caster = phantom.Session;
        caster.Mp = caster.MaxMp;
        Interlocked.Increment(ref _castsSent);
        await Send(phantom, MagicProcessOpcode.Casting, shot);
        phantom.Release = new PendingRelease(
            shot, now + shot.Skill.CastTimeMs / MillisecondsPerSecond + ReleaseSlackSeconds, shot.Skill.FlyingEffect != NoEffect);
    }

    private async Task ReleaseAsync(Phantom phantom, PendingRelease release, double now)
    {
        if (now < release.At) return;
        phantom.Release = release.Flies ? release with { Flies = false, At = now + FlightSeconds } : null;
        await Send(phantom, release.Flies ? MagicProcessOpcode.Flying : MagicProcessOpcode.Effecting, release.Shot);
    }

    private async Task AbortAsync(Phantom phantom)
    {
        if (phantom.Release is not { } release) return;
        phantom.Release = null;
        await Send(phantom, MagicProcessOpcode.Fail, release.Shot);
    }

    private Task Send(Phantom phantom, MagicProcessOpcode opcode, PhantomShot shot) =>
        magic.HandleAsync(phantom.Client, PhantomRequestPacketWriter.Magic(
            opcode, shot.Skill.Id, phantom.Session.CharacterId, shot.TargetId, shot.CentreX, shot.CentreZ));

    private PhantomShot? WaveShot(Phantom phantom, int index, IReadOnlyList<MagicData> wave, Phantom[] crowd)
    {
        for (var tried = 0; tried < wave.Count; tried++)
            if (Aim(phantom, wave[(index + tried) % wave.Count], crowd) is { } shot)
                return shot;

        return null;
    }

    private PhantomShot? NextReadyShot(Phantom phantom, Phantom[] crowd, double now)
    {
        var skills = Rotation.Skills;
        for (var tried = 0; tried < skills.Count; tried++)
        {
            var skill = skills[phantom.NextSkill++ % skills.Count];
            if (phantom.ReadyAt.TryGetValue(skill.Id, out var readyAt) && now < readyAt)
                continue;
            if (Aim(phantom, skill, crowd) is { } shot)
                return shot;
        }

        return null;
    }

    private PhantomShot? Aim(Phantom phantom, MagicData skill, Phantom[] crowd)
    {
        var caster = phantom.Session;
        if (!MagicWeaponRequirement.IsMet(skill, caster, gameData)) return null;
        return PhantomSkills.Aim(skill) switch
        {
            PhantomAim.Self => new PhantomShot(skill, caster.CharacterId, NoCentre, NoCentre),
            PhantomAim.Area => new PhantomShot(skill, MagicTargetingService.AreaTargetId, (int)caster.X, (int)caster.Z),
            PhantomAim.AllyOrSelf => new PhantomShot(
                skill, Partner(phantom, skill, crowd, PvpRules.IsAlly) ?? caster.CharacterId, NoCentre, NoCentre),
            PhantomAim.Ally => Partner(phantom, skill, crowd, PvpRules.IsAlly) is { } ally
                ? new PhantomShot(skill, ally, NoCentre, NoCentre)
                : null,
            PhantomAim.Enemy => Partner(phantom, skill, crowd, PvpRules.CanAttackPlayer) is { } enemy
                ? new PhantomShot(skill, enemy, NoCentre, NoCentre)
                : null,
            _ => null,
        };
    }

    private int? Partner(Phantom phantom, MagicData skill, Phantom[] crowd, Func<UserSession, UserSession, bool> accepts)
    {
        var caster = phantom.Session;
        var reach = targeting.CastRange(caster, skill);
        int? partner = null;
        var start = Random.Shared.Next(crowd.Length);
        for (var offset = 0; offset < crowd.Length; offset++)
        {
            var other = crowd[(start + offset) % crowd.Length].Session;
            if (other == caster || other.Hp <= 0 || !Reach.Within(caster, other, reach) || !accepts(caster, other))
                continue;
            partner = other.CharacterId;
            if (Random.Shared.Next(TargetSwitchOdds) == 0) break;
        }
        return partner;
    }

    private static ushort Wire(float metres) => (ushort)(metres * WorldMovementService.PositionScale);

    private double Now() => time.GetTimestamp() / (double)time.TimestampFrequency;
}
