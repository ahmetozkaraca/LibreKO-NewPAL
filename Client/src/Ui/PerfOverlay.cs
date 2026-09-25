using System;
using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class PerfOverlay : CanvasLayer
{
    private const int OverlayLayer = 127;
    private const int Samples = 240;
    private const double RefreshSeconds = 0.25;
    private const float PanelWidth = 260f;
    private const float GraphHeight = 64f;
    private const float MinGraphMs = 20f;
    private const float SpikeFactor = 2f;
    private const float BudgetLinePixels = 1.5f;
    private const int OutlineSize = 4;
    private const int FontSize = 13;
    private const int BytesPerSample = sizeof(float);

    private const string GraphShader = """
        shader_type canvas_item;
        uniform sampler2D samples : filter_nearest;
        uniform float scale_ms;
        uniform float budget_ms;
        uniform float spike_factor;
        uniform float line_width;
        void fragment() {
            float ms = texture(samples, vec2(UV.x, 0.5)).r;
            float height = 1.0 - UV.y;
            float bar = step(height, ms / scale_ms);
            float over = step(budget_ms, ms);
            float spike = step(budget_ms * spike_factor, ms);
            vec3 tint = mix(vec3(0.36, 1.0, 0.36), vec3(1.0, 0.82, 0.29), over);
            tint = mix(tint, vec3(1.0, 0.33, 0.33), spike);
            float line = 1.0 - step(line_width, abs(height - budget_ms / scale_ms));
            vec3 back = vec3(0.02, 0.02, 0.03);
            COLOR = vec4(mix(mix(back, tint, bar), vec3(0.9), line * 0.6), mix(0.55, 0.9, max(bar, line)));
        }
        """;

    private readonly FrameHistory _history = new(Samples);
    private readonly float[] _ordered = new float[Samples];
    private readonly byte[] _bytes = new byte[Samples * BytesPerSample];
    private Image _image = null!;
    private ImageTexture _texture = null!;
    private ShaderMaterial _graph = null!;
    private Label _text = null!;
    private double _refresh;
    private bool _timing;

    public override void _Ready()
    {
        Layer = OverlayLayer;
        _image = Image.CreateEmpty(Samples, 1, false, Image.Format.Rf);
        _texture = ImageTexture.CreateFromImage(_image);
        _graph = new ShaderMaterial { Shader = new Shader { Code = GraphShader } };
        _graph.SetShaderParameter("samples", _texture);
        _graph.SetShaderParameter("spike_factor", SpikeFactor);
        _graph.SetShaderParameter("line_width", BudgetLinePixels / GraphHeight);

        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        HudAnchor.Pin(box, HudAnchor.Spot.TopRight,
            new Vector2(HudAnchor.Edge, HudAnchor.Edge * 2f + HudAnchor.ClockHeight + MiniMap.TotalHeight),
            new Vector2(PanelWidth, 0f));
        AddChild(box);
        box.AddChild(new ColorRect
        {
            Material = _graph,
            CustomMinimumSize = new Vector2(PanelWidth, GraphHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        _text = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _text.AddThemeFontSizeOverride("font_size", FontSize);
        _text.AddThemeColorOverride("font_outline_color", Colors.Black);
        _text.AddThemeConstantOverride("outline_size", OutlineSize);
        box.AddChild(_text);
        Sync();
    }

    public override void _ExitTree() => Time(false);

    private void Sync()
    {
        bool on = Config.PerfOverlay == PerfOverlayMode.Full;
        if (Visible != on) Visible = on;
        Time(on);
    }

    private void Time(bool on)
    {
        if (_timing == on) return;
        _timing = on;
        var rid = GetViewport().GetViewportRid();
        if (on) RenderTiming.Acquire(rid);
        else RenderTiming.Release(rid);
    }

    public override void _Process(double delta)
    {
        Sync();
        if (!Visible) return;
        _history.Add((float)(delta * TimeUnits.MsPerSecond));
        _refresh += delta;
        if (_refresh < RefreshSeconds) return;
        _refresh = 0;

        float peak = _history.CopyOldestFirst(_ordered);
        Buffer.BlockCopy(_ordered, 0, _bytes, 0, _bytes.Length);
        _image.SetData(Samples, 1, false, Image.Format.Rf, _bytes);
        _texture.Update(_image);
        float budget = BudgetMs();
        _graph.SetShaderParameter(GraphParams.ScaleMs, Mathf.Max(Mathf.Max(MinGraphMs, budget * SpikeFactor), peak));
        _graph.SetShaderParameter(GraphParams.BudgetMs, budget);
        _text.Text = Describe();
    }

    private static float BudgetMs() => (float)ResolutionGovernor.FrameMs(Engine.MaxFps,
        DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen()), Config.VSync);

    private string Describe()
    {
        var rid = GetViewport().GetViewportRid();
        double fps = Engine.GetFramesPerSecond();
        double main = Performance.GetMonitor(Performance.Monitor.TimeProcess) * TimeUnits.MsPerSecond;
        double physics = Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * TimeUnits.MsPerSecond;
        double renderCpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid);
        double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        ulong draws = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        return $"FPS {fps:0}   frame {(fps > 0 ? TimeUnits.MsPerSecond / fps : 0):0.0} ms\n"
               + $"CPU {main:0.0} ms   physics {physics:0.0}   render {renderCpu:0.0}\n"
               + $"GPU {gpu:0.0} ms   draw calls {draws}\n"
               + $"players {CrowdStats.NearbyPlayers}   detailed {CrowdStats.DetailedCharacters}   "
               + $"crowd {CrowdStats.CrowdCharacters}\n"
               + $"effects {CrowdStats.LiveEffects}";
    }

    private static class GraphParams
    {
        public static readonly StringName ScaleMs = "scale_ms";
        public static readonly StringName BudgetMs = "budget_ms";
    }
}
