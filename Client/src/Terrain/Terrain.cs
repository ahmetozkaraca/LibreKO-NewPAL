using System;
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
        public Terrain3DBuilder.Prepared? Terrain3D;
        public List<(Vector3[] Vertices, int[] Indices)> Occluders = new();
    }

    private sealed class ChunkNodes
    {
        public required MeshInstance3D[] Lods;
        public required float[] Starts;
    }

    private readonly List<ChunkNodes> _chunks = new();
    private Node3D? _terrain3D;
    private Camera3D? _terrain3DCamera;
    public TerrainGrid Grid { get; } = new();

    public string ZoneStem { get; private set; } = "";

    public float WorldExtent => Grid.Heights?.WorldExtent ?? 0f;

    public float FogEnd => RenderRange.FogEnd(RenderDistance);

    public float CameraFar => RenderRange.CameraFar(RenderDistance);

    public Vector3 MapCenterGodot()
    {
        if (Grid.Heights is not { } hm) return Vector3.Zero;
        float c = (hm.MapSize - 1) * hm.CellSize * 0.5f;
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
        Grid.Orient(Transform);
    }

    public Vector3 KoToWorld(float koX, float koY, float koZ) => Grid.KoToWorld(koX, koY, koZ);

    public (float x, float z) WorldToKo(Vector3 world) => Grid.WorldToKo(world);

    public async Task<bool> BuildAsync(int zoneId)
    {
        var stem = ZoneCatalog.Stem(zoneId);
        if (stem == null) return false;
        ZoneStem = stem;
        var baked = await Task.Run(() => Bake(stem));
        if (baked == null || !IsInstanceValid(this) || !IsInsideTree()) return false;

        if (baked.Terrain3D != null)
            return FinishTerrain3D(baked);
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
        if (baked.Terrain3D != null)
            return FinishTerrain3D(baked);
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
        if (Terrain3DBuilder.Available && Terrain3DBuilder.Prepare(stem, hm) is { } prepared)
            return new Baked { Heights = hm, Ground = null, Chunks = new(), Terrain3D = prepared, Occluders = Occluders(hm) };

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

    private static List<(Vector3[] Vertices, int[] Indices)> Occluders(KoHeightmap hm)
    {
        int factor = Math.Max(1, (int)MathF.Round(KoHeightmap.KoCellSize / hm.CellSize));
        var pooled = Terrain3DLayout.MinPool(hm.Heights, hm.MapSize, factor, out int size);
        var mesher = new TerrainMesher(pooled, size, hm.CellSize * factor, withColors: false);
        var list = new List<(Vector3[] Vertices, int[] Indices)>();
        for (int cz = 0; cz < mesher.ChunksPerSide; cz++)
            for (int cx = 0; cx < mesher.ChunksPerSide; cx++)
                if (mesher.Occluder(cx, cz) is { } occluder)
                    list.Add(occluder);
        return list;
    }

    private bool FinishTerrain3D(Baked baked)
    {
        _terrain3D = Terrain3DBuilder.Create(this, baked.Terrain3D!, 1u | ItemShineLight.SceneryLayer);
        if (_terrain3D == null) return false;
        foreach (var (vertices, indices) in baked.Occluders)
            AddOccluder(vertices, indices);
        Finish(baked);
        return true;
    }

    public override void _Process(double delta)
    {
        if (_terrain3D == null) return;
        var camera = GetViewport().GetCamera3D();
        if (camera == null || camera == _terrain3DCamera) return;
        _terrain3DCamera = camera;
        Terrain3DBuilder.Follow(_terrain3D, camera);
    }

    private void Finish(Baked baked)
    {
        Grid.SetHeights(baked.Heights);
        Active = this;
        SetDebugOrientation(DefaultRot, DefaultMirX, DefaultMirZ);
    }

    public bool SampleHeight(float koX, float koZ, out float y) => Grid.SampleHeight(koX, koZ, out y);

    private void AddChunk(TerrainChunk chunk, Material material)
    {
        var lods = new MeshInstance3D[chunk.Lods.Length];
        var starts = new float[chunk.Lods.Length];
        for (int level = 0; level < lods.Length; level++)
        {
            var lod = chunk.Lods[level];
            starts[level] = lod.Start;
            using var arrays = new Godot.Collections.Array();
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

        AddOccluder(chunk.OccluderVertices, chunk.OccluderIndices);
    }

    private void AddOccluder(Vector3[] vertices, int[] indices)
    {
        var occluder = new ArrayOccluder3D();
        occluder.SetArrays(vertices, indices);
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
        if (ground.Blended)
        {
            var blend = Shaders.Material("terrain_blend");
            blend.SetShaderParameter("tiles", tiles);
            blend.SetShaderParameter("splat", ground.BuildSplatTexture());
            blend.SetShaderParameter("cell_size", baked.Heights.CellSize);
            blend.SetShaderParameter("map_cells", baked.Heights.MapSize - 1);
            blend.SetShaderParameter("layer_count", ground.TileCount);
            blend.SetShaderParameter("layer_scale", KoGroundTex.PaddedScales(ground.LayerScales));
            return blend;
        }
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
        _terrain3D = null;
        _terrain3DCamera = null;
    }
}
