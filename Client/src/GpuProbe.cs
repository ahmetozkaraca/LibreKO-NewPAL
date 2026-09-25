using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class GpuProbe : Node
{
    private const double WarmupSeconds = 0.5;
    private const double MeasureSeconds = 2.5;
    private const int Layers = 16;
    private const float LayerStep = 0.01f;
    private const float QuadSize = 2f;
    private static readonly Vector2I ProbeSize = new(1920, 1080);

    private const string ProbeShader = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, depth_test_disabled, cull_disabled;
        uniform float layer;
        void vertex() {
            POSITION = vec4(VERTEX.xy, 0.5, 1.0);
        }
        void fragment() {
            vec2 p = UV * 8.0 + layer;
            float acc = 0.0;
            for (int i = 0; i < 64; i++) {
                p = vec2(sin(p.x * 1.7 + p.y), cos(p.y * 1.3 - p.x)) * 1.01 + fract(p.yx * 0.37);
                acc += fract(p.x * p.y);
            }
            ALBEDO = vec3(acc / 64.0) * 0.02;
            ALPHA = 0.5;
        }
        """;

    private GraphicsPreset _pick;
    private SubViewport _viewport = null!;
    private readonly Series _gpuMs = new();
    private double _time;

    public static void Schedule(GraphicsPreset adapterPick)
    {
        if (Engine.GetMainLoop() is not SceneTree { Root: { } root }) return;
        root.CallDeferred(Node.MethodName.AddChild, new GpuProbe { _pick = adapterPick, Name = nameof(GpuProbe) });
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _viewport = new SubViewport
        {
            Size = ProbeSize,
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        AddChild(_viewport);
        _viewport.AddChild(new Camera3D { Current = true });
        var shader = new Shader { Code = ProbeShader };
        for (int i = 0; i < Layers; i++)
        {
            var material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("layer", i * LayerStep);
            _viewport.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(QuadSize, QuadSize) },
                MaterialOverride = material,
                Position = Vector3.Forward,
                ExtraCullMargin = QuadSize,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        RenderingServer.ViewportSetMeasureRenderTime(_viewport.GetViewportRid(), true);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        if (_time < WarmupSeconds) return;
        double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport.GetViewportRid());
        if (gpu > 0) _gpuMs.Add(gpu);
        if (_time < WarmupSeconds + MeasureSeconds) return;
        Config.RefineDetectedPreset(_pick, _gpuMs.Average);
        QueueFree();
    }
}
