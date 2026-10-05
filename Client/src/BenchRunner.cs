using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using LibreKO.Domain;
using LibreKO.Network;

namespace LibreKO;

public partial class BenchRunner : Node
{
    public static BenchPlan? Active { get; private set; }

    private const string ReportDir = "user://bench";
    private const string CrowdCommand = "+crowd";
    private const string CrowdOff = "off";
    private const byte GeneralChat = 1;
    private const double SampleInterval = 1.0;
    private const double BytesPerMegabyte = 1024.0 * 1024.0;
    private const int ValueDigits = 3;
    private const int MsDigits = 2;
    private const int SectionDigits = 3;
    private const int FpsDigits = 1;
    private const string StampFormat = "s";
    private const string FileStampFormat = "yyyyMMdd-HHmmss";
    private const string CustomPrefix = "custom/";
    private const string ThreadModelSetting = "rendering/driver/threads/thread_model";
    private const string PhysicsEngineSetting = "physics/3d/physics_engine";
    private const int ExitLayer = 250;

    private enum Stage { WaitingWorld, Warmup, Recording, Done }

    private BenchPlan _plan = null!;
    private readonly FrameStats _frames = new();
    private readonly SectionWindow _sectionWindow = new((int)Perf.Section.Count);
    private readonly Dictionary<string, Series> _series = new();
    private Stage _stage = Stage.WaitingWorld;
    private double _stageTime;
    private double _sampleTime;
    private bool _summoned;
    private DateTime _started;
    private readonly int[] _gcAtStart = new int[GC.MaxGeneration + 1];
    private TimeSpan _gcPauseAtStart;
    private StringName[] _customMonitors = Array.Empty<StringName>();
    private Series[] _customSeries = Array.Empty<Series>();
    private bool _timing;
    private Rid _viewportRid;
    private Series _drawCalls = null!, _objects = null!, _primitives = null!, _shadowDrawCalls = null!;
    private Series _renderCpu = null!, _renderGpu = null!, _process = null!, _nodeProcess = null!, _physics = null!;
    private Series _fxParts = null!, _crowdNearby = null!, _crowdDetailed = null!, _crowdGpu = null!, _crowdEffects = null!;
    private Series _players = null!, _npcs = null!, _shown = null!, _nodes = null!;
    private Series _tierTotal = null!, _tierFull = null!, _tierThrottled = null!, _tierCrowd = null!, _tierOff = null!;
    private Series _staticMemory = null!, _videoMemory = null!, _managedMemory = null!;

    public static void Log(string message)
    {
        if (Active != null) GD.Print($"[bench] {message}");
    }

    public static void Start(Node anchor, BenchPlan plan)
    {
        if (Active != null) return;
        Active = plan;
        Log($"armed: crowd {plan.Crowd}, warm-up {plan.WarmupSeconds} s, record {plan.RecordSeconds} s");
        Config.ApplyBenchOverrides(plan.Preset, plan.RenderScale, plan.FpsCap);
        anchor.GetTree().Root.CallDeferred(Node.MethodName.AddChild, new BenchRunner { _plan = plan, Name = nameof(BenchRunner) });
    }

    public override void _Ready() => ProcessMode = ProcessModeEnum.Always;

    public override void _Process(double delta)
    {
        _stageTime += delta;
        switch (_stage)
        {
            case Stage.WaitingWorld:
                if (GetTree().CurrentScene is not World { BenchReady: true }) return;
                Summon();
                Advance(Stage.Warmup);
                break;
            case Stage.Warmup:
                if (_stageTime < _plan.WarmupSeconds) return;
                BeginRecording();
                break;
            case Stage.Recording:
                Record(delta);
                if (_stageTime >= _plan.RecordSeconds) Finish();
                break;
        }
    }

    private void Advance(Stage stage)
    {
        _stage = stage;
        _stageTime = 0;
    }

    private void Summon()
    {
        Log($"in the world, summoning {_plan.Crowd} phantom players");
        if (_plan.Crowd <= 0) return;
        Net.I.SendChat($"{CrowdCommand} {CrowdOff}", GeneralChat);
        Net.I.SendChat($"{CrowdCommand} {_plan.Crowd}", GeneralChat);
        foreach (string step in _plan.CrowdSetup ?? [])
            Net.I.SendChat($"{CrowdCommand} {step}", GeneralChat);
        _summoned = true;
    }

    private void BeginRecording()
    {
        _viewportRid = GetViewport().GetViewportRid();
        if (!_timing) RenderTiming.Acquire(_viewportRid);
        _timing = true;
        _frames.Clear();
        _series.Clear();
        PrepareSeries();
        _started = DateTime.Now;
        for (int g = 0; g < _gcAtStart.Length; g++) _gcAtStart[g] = GC.CollectionCount(g);
        _gcPauseAtStart = GC.GetTotalPauseDuration();
        _sampleTime = SampleInterval;
        _sectionWindow.Begin(Perf.TotalTicks, Perf.TotalCalls, Engine.GetProcessFrames());
        Log("recording");
        Advance(Stage.Recording);
    }

    private void PrepareSeries()
    {
        _drawCalls = SeriesFor("draw_calls");
        _objects = SeriesFor("objects");
        _primitives = SeriesFor("primitives");
        _shadowDrawCalls = SeriesFor("shadow_draw_calls");
        _renderCpu = SeriesFor("render_cpu_ms");
        _renderGpu = SeriesFor("render_gpu_ms");
        _process = SeriesFor("process_ms");
        _nodeProcess = SeriesFor("node_process_ms");
        _physics = SeriesFor("physics_ms");
        _fxParts = SeriesFor("fx_live_parts");
        _crowdNearby = SeriesFor("crowd_nearby_players");
        _crowdDetailed = SeriesFor("crowd_detailed_characters");
        _crowdGpu = SeriesFor("crowd_gpu_characters");
        _crowdEffects = SeriesFor("crowd_live_effects");
        _players = SeriesFor("players");
        _npcs = SeriesFor("npcs");
        _shown = SeriesFor("shown_entities");
        _nodes = SeriesFor("nodes");
        _tierTotal = SeriesFor("entity_tiers_total");
        _tierFull = SeriesFor("entity_tiers_anim_full");
        _tierThrottled = SeriesFor("entity_tiers_anim_throttled");
        _tierCrowd = SeriesFor("entity_tiers_crowd");
        _tierOff = SeriesFor("entity_tiers_anim_off");
        _staticMemory = SeriesFor("static_memory_mb");
        _videoMemory = SeriesFor("video_memory_mb");
        _managedMemory = SeriesFor("managed_memory_mb");
        var names = Performance.GetCustomMonitorNames();
        _customMonitors = [.. names];
        ((Godot.Collections.Array)names).Dispose();
        _customSeries = new Series[_customMonitors.Length];
        for (int i = 0; i < _customMonitors.Length; i++)
            _customSeries[i] = SeriesFor(CustomPrefix + _customMonitors[i]);
    }

    private Series SeriesFor(string key)
    {
        if (!_series.TryGetValue(key, out var series)) _series[key] = series = new Series();
        return series;
    }

    private void Record(double delta)
    {
        _frames.Add(delta * TimeUnits.MsPerSecond);
        _drawCalls.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));
        _objects.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame));
        _primitives.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame));
        _process.Add(Performance.GetMonitor(Performance.Monitor.TimeProcess) * TimeUnits.MsPerSecond);
        _nodeProcess.Add(FrameProbe.NodeProcessMs);
        _physics.Add(Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * TimeUnits.MsPerSecond);
        _fxParts.Add(FxSystem.Budget.LiveParts);
        _crowdNearby.Add(CrowdStats.NearbyPlayers);
        _crowdDetailed.Add(CrowdStats.DetailedCharacters);
        _crowdGpu.Add(CrowdStats.CrowdCharacters);
        _crowdEffects.Add(CrowdStats.LiveEffects);
        var tiers = Perf.EntityTiers;
        _tierTotal.Add(tiers.Total);
        _tierFull.Add(tiers.Full);
        _tierThrottled.Add(tiers.Mid);
        _tierCrowd.Add(tiers.Far);
        _tierOff.Add(tiers.Off);
        for (int i = 0; i < _customMonitors.Length; i++)
            _customSeries[i].Add(Performance.GetCustomMonitor(_customMonitors[i]).AsDouble());

        _sampleTime += delta;
        if (_sampleTime < SampleInterval) return;
        _sampleTime = 0;
        _shadowDrawCalls.Add(GetViewport().GetRenderInfo(Viewport.RenderInfoType.Shadow, Viewport.RenderInfo.DrawCallsInFrame));
        _renderCpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(_viewportRid));
        _renderGpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewportRid));
        if (GetTree().CurrentScene is World world)
        {
            var counts = world.BenchEntityCounts();
            _players.Add(counts.Players);
            _npcs.Add(counts.Npcs);
            _shown.Add(counts.Shown);
        }
        _nodes.Add(Performance.GetMonitor(Performance.Monitor.ObjectNodeCount));
        _staticMemory.Add(Performance.GetMonitor(Performance.Monitor.MemoryStatic) / BytesPerMegabyte);
        _videoMemory.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / BytesPerMegabyte);
        _managedMemory.Add(GC.GetTotalMemory(false) / BytesPerMegabyte);
    }

    private void Finish()
    {
        Advance(Stage.Done);
        if (_summoned) Net.I.SendChat($"{CrowdCommand} {CrowdOff}", GeneralChat);
        if (_timing) RenderTiming.Release(_viewportRid);
        _timing = false;
        string path = WriteReport(_frames.Summarize());
        Log($"report written to {path}");
        Active = null;
        Config.EndBenchOverrides();
        if (_plan.QuitWhenDone) _ = Diag.Guard("bench-exit", () => Shutdown.Begin(this, ExitLayer));
        else QueueFree();
    }

    private string WriteReport(FrameSummary frames)
    {
        var vp = GetViewport();
        var window = DisplayServer.WindowGetSize();
        var series = new SortedDictionary<string, object>();
        foreach (var (key, s) in _series)
            series[key] = new { average = Math.Round(s.Average, ValueDigits), max = Math.Round(s.Max, ValueDigits) };
        var collections = new int[_gcAtStart.Length];
        for (int g = 0; g < collections.Length; g++) collections[g] = GC.CollectionCount(g) - _gcAtStart[g];
        var sections = new List<object>();
        foreach (var section in _sectionWindow.End(Perf.TotalTicks, Perf.TotalCalls, Engine.GetProcessFrames(), Stopwatch.Frequency / TimeUnits.MsPerSecond))
            sections.Add(new
            {
                name = ((Perf.Section)section.Section).ToString(),
                ms_per_frame = Math.Round(section.MsPerFrame, SectionDigits),
                calls_per_frame = Math.Round(section.CallsPerFrame, SectionDigits),
            });
        var report = new
        {
            started = _started.ToString(StampFormat),
            adapter = RenderingServer.GetVideoAdapterName(),
            renderer = RenderingServer.GetCurrentRenderingMethod(),
            window = $"{window.X}x{window.Y}",
            render_scale = vp.Scaling3DScale,
            scaling_mode = vp.Scaling3DMode.ToString(),
            preset = GraphicsPresets.Match(Config.Graphics).ToString(),
            overrides = new { preset = _plan.Preset?.ToString(), scale = _plan.RenderScale, fps = _plan.FpsCap },
            settings = Config.Graphics,
            crowd_applied = CrowdSettings.Current,
            display = new
            {
                fps_limit = Engine.MaxFps,
                vsync = Config.VSyncMode.ToString(),
                window_mode = Config.WindowMode.ToString(),
                world_effects = Config.FxAmbient,
                damage_numbers = Config.DamageNumbers,
            },
            engine = new
            {
                thread_model = ProjectSettings.GetSetting(ThreadModelSetting).AsInt32(),
                physics_engine = ProjectSettings.GetSetting(PhysicsEngineSetting).AsString(),
            },
            crowd_requested = _plan.Crowd,
            crowd_setup = _plan.CrowdSetup ?? [],
            warmup_seconds = _plan.WarmupSeconds,
            frames = new
            {
                count = frames.Frames,
                seconds = Math.Round(frames.Seconds, MsDigits),
                average_fps = Math.Round(frames.AverageFps, FpsDigits),
                median_ms = Math.Round(frames.MedianMs, MsDigits),
                p95_ms = Math.Round(frames.P95Ms, MsDigits),
                p99_ms = Math.Round(frames.P99Ms, MsDigits),
                worst_ms = Math.Round(frames.WorstMs, MsDigits),
                one_percent_low_fps = Math.Round(frames.OnePercentLowFps, FpsDigits),
                frames_over_33ms = frames.FramesOverBudget,
            },
            gc = new
            {
                collections,
                pause_ms = Math.Round((GC.GetTotalPauseDuration() - _gcPauseAtStart).TotalMilliseconds, MsDigits),
            },
            sections,
            series,
        };
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(ReportDir));
        string file = Path.Combine(ProjectSettings.GlobalizePath(ReportDir), $"bench-{_started.ToString(FileStampFormat)}.json");
        var json = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        File.WriteAllText(file, JsonSerializer.Serialize(report, json));
        return file;
    }
}
