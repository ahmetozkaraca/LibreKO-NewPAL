using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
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

    private enum Stage { WaitingWorld, Warmup, Recording, Done }

    private BenchPlan _plan = null!;
    private readonly FrameStats _frames = new();
    private readonly Dictionary<string, Series> _series = new();
    private Stage _stage = Stage.WaitingWorld;
    private double _stageTime;
    private double _sampleTime;
    private bool _summoned;
    private DateTime _started;

    public static void Log(string message)
    {
        if (Active != null) GD.Print($"[bench] {message}");
    }

    public static void Start(Node anchor, BenchPlan plan)
    {
        if (Active != null) return;
        Active = plan;
        Log($"armed: crowd {plan.Crowd}, warm-up {plan.WarmupSeconds} s, record {plan.RecordSeconds} s");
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
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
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
        if (!Config.DynamicResolution)
            RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), false);
        string path = WriteReport(_frames.Summarize());
        Log($"report written to {path}");
        Active = null;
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
            settings = new
            {
                shadows = Config.ShadowLevel.ToString(),
                ssao = Config.Ssao,
                bloom = Config.Bloom,
                clouds = Config.Clouds,
                anti_alias = Config.AntiAlias.ToString(),
                upscale = Config.Upscale.ToString(),
                view_distance = Config.ViewDistance,
                fx_distance = Config.FxDistance,
                others_fx = Config.OthersFx.ToString(),
                dynamic_resolution = Config.DynamicResolution,
                fps_limit = Engine.MaxFps,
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
        File.WriteAllText(file, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return file;
    }
}
