using System;
using System.Collections.Generic;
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
    private const double MsPerSecond = 1000.0;
    private const double SampleInterval = 1.0;
    private const double BytesPerMegabyte = 1024.0 * 1024.0;
    private const int ValueDigits = 3;
    private const int MsDigits = 2;
    private const int FpsDigits = 1;
    private const string StampFormat = "s";
    private const string FileStampFormat = "yyyyMMdd-HHmmss";
    private const string CustomPrefix = "custom/";
    private const string ThreadModelSetting = "rendering/driver/threads/thread_model";
    private const string PhysicsEngineSetting = "physics/3d/physics_engine";

    private enum Stage { WaitingWorld, Warmup, Recording, Done }

    private BenchPlan _plan = null!;
    private readonly FrameStats _frames = new();
    private readonly Dictionary<string, Series> _series = new();
    private Stage _stage = Stage.WaitingWorld;
    private double _stageTime;
    private double _sampleTime;
    private bool _summoned;
    private DateTime _started;
    private StringName[] _customMonitors = Array.Empty<StringName>();
    private bool _timing;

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
        _summoned = true;
    }

    private void BeginRecording()
    {
        if (!_timing) RenderTiming.Acquire(GetViewport().GetViewportRid());
        _timing = true;
        _customMonitors = [.. Performance.GetCustomMonitorNames()];
        _frames.Clear();
        _series.Clear();
        _started = DateTime.Now;
        _sampleTime = SampleInterval;
        Log("recording");
        Advance(Stage.Recording);
    }

    private void Record(double delta)
    {
        _frames.Add(delta * MsPerSecond);
        var vp = GetViewport();
        var rid = vp.GetViewportRid();
        Add("draw_calls", RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));
        Add("objects", RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame));
        Add("primitives", RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame));
        Add("shadow_draw_calls", vp.GetRenderInfo(Viewport.RenderInfoType.Shadow, Viewport.RenderInfo.DrawCallsInFrame));
        Add("render_cpu_ms", RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid));
        Add("render_gpu_ms", RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid));
        Add("process_ms", Performance.GetMonitor(Performance.Monitor.TimeProcess) * MsPerSecond);
        Add("physics_ms", Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * MsPerSecond);
        Add("fx_live_parts", FxSystem.Budget.LiveParts);
        Add("crowd_nearby_players", CrowdStats.NearbyPlayers);
        Add("crowd_detailed_characters", CrowdStats.DetailedCharacters);
        Add("crowd_gpu_characters", CrowdStats.CrowdCharacters);
        Add("crowd_live_effects", CrowdStats.LiveEffects);
        foreach (var monitor in _customMonitors)
            Add(CustomPrefix + monitor, Performance.GetCustomMonitor(monitor).AsDouble());

        _sampleTime += delta;
        if (_sampleTime < SampleInterval) return;
        _sampleTime = 0;
        if (GetTree().CurrentScene is World world)
        {
            var counts = world.BenchEntityCounts();
            Add("players", counts.Players);
            Add("npcs", counts.Npcs);
            Add("shown_entities", counts.Shown);
        }
        Add("nodes", Performance.GetMonitor(Performance.Monitor.ObjectNodeCount));
        Add("static_memory_mb", Performance.GetMonitor(Performance.Monitor.MemoryStatic) / BytesPerMegabyte);
        Add("video_memory_mb", RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / BytesPerMegabyte);
        Add("managed_memory_mb", GC.GetTotalMemory(false) / BytesPerMegabyte);
    }

    private void Add(string key, double value)
    {
        if (!_series.TryGetValue(key, out var series)) _series[key] = series = new Series();
        series.Add(value);
    }

    private void Finish()
    {
        Advance(Stage.Done);
        if (_summoned) Net.I.SendChat($"{CrowdCommand} {CrowdOff}", GeneralChat);
        if (_timing) RenderTiming.Release(GetViewport().GetViewportRid());
        _timing = false;
        string path = WriteReport(_frames.Summarize());
        Log($"report written to {path}");
        Active = null;
        Config.EndBenchOverrides();
        if (_plan.QuitWhenDone) GetTree().Quit();
        else QueueFree();
    }

    private string WriteReport(FrameSummary frames)
    {
        var vp = GetViewport();
        var window = DisplayServer.WindowGetSize();
        var series = new SortedDictionary<string, object>();
        foreach (var (key, s) in _series)
            series[key] = new { average = Math.Round(s.Average, ValueDigits), max = Math.Round(s.Max, ValueDigits) };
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
            series,
        };
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(ReportDir));
        string file = Path.Combine(ProjectSettings.GlobalizePath(ReportDir), $"bench-{_started.ToString(FileStampFormat)}.json");
        var json = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        File.WriteAllText(file, JsonSerializer.Serialize(report, json));
        return file;
    }
}
