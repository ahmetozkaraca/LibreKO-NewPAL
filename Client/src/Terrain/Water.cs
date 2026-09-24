using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace LibreKO;

public partial class Water : Node3D
{
    private const ulong WaveSeedA = 1337;
    private const ulong WaveSeedB = 7919;
    private const float WaveStrengthA = 2.2f;
    private const float WaveStrengthB = 1.6f;
    private const string RefractingShader = "water";
    private const string SimpleShader = "water_simple";

    private readonly List<MeshInstance3D> _patches = new();
    private ShaderMaterial? _riverMat, _stillMat;

    public bool HasWater => _patches.Count > 0;

    public void SetParam(string name, Variant value)
    {
        _riverMat?.SetShaderParameter(name, value);
        _stillMat?.SetShaderParameter(name, value);
    }

    public bool Build(Terrain terrain, string stem)
    {
        var water = KoWater.LoadJson(stem);
        if (water == null)
            return false;

        _riverMat = MakeWaterMaterial(flowing: true);
        _stillMat = MakeWaterMaterial(flowing: false);

        foreach (var p in water.Patches)
        {
            var corners = new Vector3[p.Verts.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                var ko = p.Verts[i];
                corners[i] = terrain.KoToWorld(ko.X, ko.Y, ko.Z);
            }
            var material = IsStill(p.Tex) ? _stillMat : _riverMat;
            foreach (var tile in WaterMesher.Build(corners, p.Cols, p.Rows))
            {
                var mi = new MeshInstance3D
                {
                    Mesh = MeshOf(tile),
                    MaterialOverride = material,
                    GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                    VisibilityRangeEndMargin = RenderRange.Hysteresis,
                    VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled,
                };
                AddChild(mi);
                _patches.Add(mi);
            }
        }

        ApplyRange(terrain.RenderDistance);
        return true;
    }

    public void ApplyRange(float renderDistance)
    {
        foreach (var mi in _patches)
            mi.VisibilityRangeEnd = renderDistance;
    }

    public void ApplyQuality()
    {
        var shader = Shaders.Get(Config.WaterRefraction ? RefractingShader : SimpleShader);
        if (_riverMat != null) _riverMat.Shader = shader;
        if (_stillMat != null) _stillMat.Shader = shader;
    }

    private static ArrayMesh MeshOf(WaterTile tile)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = tile.Vertices;
        arrays[(int)Mesh.ArrayType.TexUV] = tile.Uvs;
        arrays[(int)Mesh.ArrayType.Normal] = tile.Normals;
        arrays[(int)Mesh.ArrayType.Index] = tile.Indices;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static bool IsStill(string tex)
        => tex.Contains("pond") || tex.Contains("nomaldark");

    private static ShaderMaterial MakeWaterMaterial(bool flowing)
    {
        var mat = Shaders.Material(Config.WaterRefraction ? RefractingShader : SimpleShader);
        var (nA, nB) = WaveNormals();
        mat.SetShaderParameter("wave_normal_a", nA);
        mat.SetShaderParameter("wave_normal_b", nB);
        mat.SetShaderParameter("wave_speed", 1.8f);
        mat.SetShaderParameter("wave_amp", 0.17f);
        mat.SetShaderParameter("scroll_a", flowing ? new Vector2(0.045f, 0.028f) : new Vector2(0.030f, 0.018f));
        mat.SetShaderParameter("scroll_b", flowing ? new Vector2(-0.032f, 0.040f) : new Vector2(-0.022f, 0.028f));
        mat.SetShaderParameter("nmap_scale", 0.025f);
        mat.SetShaderParameter("normal_strength", 0.08f);
        mat.SetShaderParameter("absorption", 0.08f);
        mat.SetShaderParameter("rough_min", 0.215f);
        mat.SetShaderParameter("spec_amt", 0.06f);
        mat.SetShaderParameter("foam_depth", 0.45f);
        mat.SetShaderParameter("foam_amount", 0.18f);
        mat.SetShaderParameter("deep_color", new Color(0.05f, 0.16f, 0.21f));
        mat.SetShaderParameter("shallow_color", new Color(0.10f, 0.30f, 0.36f));
        mat.SetShaderParameter("foam_color", new Color(0.92f, 0.96f, 0.98f));
        return mat;
    }

    private static Task<(byte[] A, byte[] B)>? _waveBake;
    private static (Texture2D, Texture2D)? _waveNormals;

    public static void WarmNormals()
    {
        if (_waveBake != null) return;
        var a = PlanWaves(WaveSeedA);
        var b = PlanWaves(WaveSeedB);
        _waveBake = Task.Run(() => (a.Bake(WaveStrengthA), b.Bake(WaveStrengthB)));
    }

    private static WaveNormalMap PlanWaves(ulong seed)
    {
        var rng = new RandomNumberGenerator { Seed = seed };
        var jitter = new float[WaveNormalMap.Layers];
        var phase = new float[WaveNormalMap.Layers];
        for (int i = 0; i < WaveNormalMap.Layers; i++)
        {
            jitter[i] = rng.RandfRange(-WaveNormalMap.AngleJitter, WaveNormalMap.AngleJitter);
            phase[i] = rng.RandfRange(0f, Mathf.Tau);
        }
        return new WaveNormalMap(jitter, phase);
    }

    private static (Texture2D, Texture2D) WaveNormals()
    {
        if (_waveNormals.HasValue) return _waveNormals.Value;
        WarmNormals();
        var (a, b) = _waveBake!.Result;
        _waveNormals = (NormalTexture(a), NormalTexture(b));
        return _waveNormals.Value;
    }

    private static ImageTexture NormalTexture(byte[] rgba)
    {
        var img = Image.CreateFromData(WaveNormalMap.Size, WaveNormalMap.Size, false, Image.Format.Rgba8, rgba);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    public override void _ExitTree()
    {
        _patches.Clear();
    }
}
