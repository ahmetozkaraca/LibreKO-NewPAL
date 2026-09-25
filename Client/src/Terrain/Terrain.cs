using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace LibreKO;

public partial class Terrain : Node3D
{
    private const int ChunkBatch = 16;

    public float RenderDistance = RenderRange.Terrain(Config.ViewDistance);
    public float Detail = Config.TerrainDetail;

    private sealed class Baked
    {
        public required KoHeightmap Heights;
        public required KoGroundTex? Ground;
        public required List<TerrainChunk> Chunks;
    }

    private sealed class ChunkNodes
    {
        public required MeshInstance3D[] Lods;
        public required float[] Starts;
    }

    private readonly List<ChunkNodes> _chunks = new();
    private KoHeightmap? _hm;

    public string ZoneStem { get; private set; } = "";

    public float WorldExtent => _hm != null ? _hm.WorldExtent : 0f;

    public float FogEnd => RenderRange.FogEnd(RenderDistance);

    public float CameraFar => RenderRange.CameraFar(RenderDistance);

    public Vector3 MapCenterGodot()
    {
        if (_hm == null) return Vector3.Zero;
        float c = (_hm.MapSize - 1) * _hm.CellSize * 0.5f;
        return Coord.ToGodot(c, 0, c);
    }

    public const int DefaultRot = 0;
    public const bool DefaultMirX = false;
    public const bool DefaultMirZ = false;

    public void SetDebugOrientation(int rotQuarters, bool mirX, bool mirZ)
    {
        var pivot = MapCenterGodot();
        var basis = Basis.Identity.Scaled(new Vector3(mirX ? -1f : 1f, 1f, mirZ ? -1f : 1f));
        basis = new Basis(Vector3.Up, Mathf.DegToRad(-90f * rotQuarters)) * basis;
        Transform = new Transform3D(basis, pivot - basis * pivot);
    }

    public Vector3 KoToWorld(float koX, float koY, float koZ)
        => Transform * Coord.ToGodot(koX, koY, koZ);

    public (float x, float z) WorldToKo(Vector3 world)
    {
        var local = Transform.AffineInverse() * world;
        return Coord.ToKo(local.X, local.Z);
    }

    public async Task<bool> BuildAsync(int zoneId)
    {
        var stem = ZoneCatalog.Stem(zoneId);
        if (stem == null) return false;
        ZoneStem = stem;
        var baked = await Task.Run(() => Bake(stem));
        if (baked == null || !IsInstanceValid(this) || !IsInsideTree()) return false;

        var material = MakeMaterial(baked);
        for (int i = 0; i < baked.Chunks.Count; i++)
        {
            AddChunk(baked.Chunks[i], material);
            if ((i + 1) % ChunkBatch != 0) continue;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInstanceValid(this) || !IsInsideTree()) return false;
        }
        Finish(baked);
        return true;
    }

    public bool BuildStem(string stem)
    {
        ZoneStem = stem;
        var baked = Bake(stem);
        if (baked == null) return false;
        var material = MakeMaterial(baked);
        foreach (var chunk in baked.Chunks)
            AddChunk(chunk, material);
        Finish(baked);
        return true;
    }

    private static Baked? Bake(string stem)
    {
        var hm = KoHeightmap.LoadPng(stem);
        if (hm == null || hm.MapSize < 2)
            return null;

        var ground = KoGroundTex.LoadPng(stem);
        if (ground != null && ground.MapSize != hm.MapSize)
        {
            GD.PrintErr($"[terrain] {stem} splat mapSize {ground.MapSize} != hmap {hm.MapSize}; ignoring tiles");
            ground = null;
        }
        ground?.BuildMips();

        var mesher = new TerrainMesher(hm.Heights, hm.MapSize, hm.CellSize, withColors: ground == null);
        var chunks = new List<TerrainChunk>();
        for (int cz = 0; cz < mesher.ChunksPerSide; cz++)
            for (int cx = 0; cx < mesher.ChunksPerSide; cx++)
                if (mesher.Build(cx, cz) is { } chunk)
                    chunks.Add(chunk);
        return new Baked { Heights = hm, Ground = ground, Chunks = chunks };
    }

    private void Finish(Baked baked)
    {
        _hm = baked.Heights;
        Active = this;
        SetDebugOrientation(DefaultRot, DefaultMirX, DefaultMirZ);
        int tileCount = baked.Ground?.TileCount ?? 0;
        GD.Print($"[terrain] {ZoneStem}: {(tileCount > 0 ? $"{tileCount} tile layers" : "height-tint fallback")}, "
                 + $"{baked.Chunks.Count} chunks");
    }

    public bool SampleHeight(float worldX, float worldZ, out float y)
    {
        y = 0f;
        if (_hm == null) return false;

        float cell = _hm.CellSize;
        float gx = worldX / cell;
        float gz = worldZ / cell;
        int x0 = Mathf.FloorToInt(gx);
        int z0 = Mathf.FloorToInt(gz);
        int n = _hm.MapSize;
        if (x0 < 0 || z0 < 0 || x0 >= n - 1 || z0 >= n - 1)
            return false;

        float fx = gx - x0;
        float fz = gz - z0;
        float h00 = _hm.HeightAt(x0, z0);
        float h10 = _hm.HeightAt(x0 + 1, z0);
        float h01 = _hm.HeightAt(x0, z0 + 1);
        float h11 = _hm.HeightAt(x0 + 1, z0 + 1);
        float a = Mathf.Lerp(h00, h10, fx);
        float b = Mathf.Lerp(h01, h11, fx);
        y = Mathf.Lerp(a, b, fz);
        return true;
    }

    private void AddChunk(TerrainChunk chunk, Material material)
    {
        var lods = new MeshInstance3D[chunk.Lods.Length];
        var starts = new float[chunk.Lods.Length];
        for (int level = 0; level < lods.Length; level++)
        {
            var lod = chunk.Lods[level];
            starts[level] = lod.Start;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = lod.Positions;
            arrays[(int)Mesh.ArrayType.Normal] = lod.Normals;
            if (lod.Colors != null) arrays[(int)Mesh.ArrayType.Color] = lod.Colors;
            arrays[(int)Mesh.ArrayType.Index] = lod.Indices;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            var mi = new MeshInstance3D
            {
                Mesh = mesh,
                Layers = 1u | ItemShineLight.SceneryLayer,
                MaterialOverride = material,
                CustomAabb = chunk.Bounds,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided,
                VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled,
            };
            lods[level] = mi;
            AddChild(mi);
        }

        var nodes = new ChunkNodes { Lods = lods, Starts = starts };
        ApplyRanges(nodes);
        _chunks.Add(nodes);

        var occluder = new ArrayOccluder3D();
        occluder.SetArrays(chunk.OccluderVertices, chunk.OccluderIndices);
        AddChild(new OccluderInstance3D { Occluder = occluder });
    }

    private void ApplyRanges(ChunkNodes nodes)
    {
        for (int level = 0; level < nodes.Lods.Length; level++)
        {
            var range = RenderRange.Lod(nodes.Starts, level, RenderDistance, Detail);
            var mi = nodes.Lods[level];
            mi.Visible = range.Visible;
            mi.VisibilityRangeBegin = range.Begin;
            mi.VisibilityRangeEnd = range.End;
            mi.VisibilityRangeEndMargin = range.EndMargin;
        }
    }

    public void ApplyViewDistance()
    {
        RenderDistance = RenderRange.Terrain(Config.ViewDistance);
        Detail = Config.TerrainDetail;
        foreach (var chunk in _chunks)
            ApplyRanges(chunk);
    }

    private static Material MakeMaterial(Baked baked)
    {
        if (baked.Ground is not { } ground)
            return new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1.0f };

        var tiles = ground.BuildTextureArray();
        var material = Shaders.Material("terrain_tile");
        material.SetShaderParameter("tiles", tiles);
        material.SetShaderParameter("tiles_srgb", tiles);
        material.SetShaderParameter("splat", ground.BuildSplatTexture());
        material.SetShaderParameter("cell_size", baked.Heights.CellSize);
        material.SetShaderParameter("map_cells", baked.Heights.MapSize - 1);
        return material;
    }

    public static Terrain? Active { get; private set; }

    public override void _ExitTree()
    {
        if (Active == this) Active = null;
        _chunks.Clear();
    }
}
