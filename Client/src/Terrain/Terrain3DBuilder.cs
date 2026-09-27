using Godot;
using FileAccess = Godot.FileAccess;

namespace LibreKO;

public static class Terrain3DBuilder
{
    public const string TerrainClass = "Terrain3D";
    private const string TextureClass = "Terrain3DTextureAsset";
    private const int CollisionDisabled = 0;
    private const int BackgroundNone = 0;
    private const int ShadowsOn = 1;
    private const float NoHeightOffset = 0f;
    private const float UnitHeightScale = 1f;

    public static bool Available => ClassDB.ClassExists(TerrainClass);

    public sealed class Prepared
    {
        public required KoTerrain3D Descriptor;
        public required Terrain3DLayout.Area Area;
        public required Image Height;
        public required Image Control;
        public required Image Colors;
        public required Image[] Albedo;
        public required Image[] Normal;
    }

    public static Prepared? Prepare(string stem, KoHeightmap hm)
    {
        var desc = KoTerrain3D.Load(stem);
        if (desc == null || !Mathf.IsEqualApprox(desc.CellSize, hm.CellSize)) return null;
        string folder = KoTerrain3D.Folder(stem);

        var controlBytes = LoadRgba(folder + desc.Control, hm.MapSize);
        if (controlBytes == null) return null;
        var control = new uint[hm.MapSize * hm.MapSize];
        System.Buffer.BlockCopy(controlBytes, 0, control, 0, control.Length * sizeof(uint));
        var colors = desc.ColorMap.Length > 0 ? LoadRgba(folder + desc.ColorMap, hm.MapSize) : null;

        Terrain3DLayout.ApronField? apron = null;
        if (desc.Border is { } b && KoHeightmap.LoadFloatPng(folder + b.File) is { } a)
            apron = new Terrain3DLayout.ApronField
            {
                Heights = a.Heights, Size = a.Size, Cell = b.CellSize, OriginX = b.OriginX, OriginZ = b.OriginZ,
                Blend = b.Blend, BaseLayer = b.BaseLayer, SteepLayer = b.SteepLayer, SlopeLow = b.SlopeLow,
                SlopeHigh = b.SlopeHigh,
            };

        var area = Terrain3DLayout.Plan(hm, apron, desc.RegionSize);
        var albedo = new Image[desc.Layers.Length];
        var normal = new Image[desc.Layers.Length];
        for (int i = 0; i < desc.Layers.Length; i++)
        {
            var al = LoadDds(KoTerrain3D.MaterialDir + desc.Layers[i].Albedo);
            var nr = LoadDds(KoTerrain3D.MaterialDir + desc.Layers[i].Normal);
            if (al == null || nr == null) return null;
            albedo[i] = al;
            normal[i] = nr;
        }

        var heights = Terrain3DLayout.Heights(hm, apron, area);
        return new Prepared
        {
            Descriptor = desc,
            Area = area,
            Height = RfImage(heights, area.Side),
            Control = RfImage(Terrain3DLayout.Controls(hm, control, apron, heights, area), area.Side),
            Colors = Image.CreateFromData(area.Side, area.Side, false, Image.Format.Rgba8,
                Terrain3DLayout.Colors(hm, colors, area)),
            Albedo = albedo,
            Normal = normal,
        };
    }

    public static Node3D? Create(Node parent, Prepared p, uint renderLayers)
    {
        if (ClassDB.Instantiate(TerrainClass).AsGodotObject() is not Node3D terrain) return null;
        var desc = p.Descriptor;
        terrain.Name = TerrainClass;
        terrain.Set("region_size", desc.RegionSize);
        terrain.Set("vertex_spacing", desc.CellSize);
        terrain.Set("mesh_size", desc.MeshSize);
        terrain.Set("mesh_lods", desc.MeshLods);
        terrain.Set("render_layers", renderLayers);
        terrain.Set("cast_shadows", ShadowsOn);
        terrain.Set("collision_mode", CollisionDisabled);
        terrain.Set("show_checkered", false);
        parent.AddChild(terrain);

        var material = terrain.Get("material").AsGodotObject();
        material.Set("world_background", BackgroundNone);
        material.Set("show_checkered", false);
        foreach (var sp in desc.Shader)
            material.Call("set_shader_param", sp.Name, ShaderValue(sp));
        AddTextures(terrain.Get("assets").AsGodotObject(), p);

        var images = new Godot.Collections.Array { p.Height, p.Control, p.Colors };
        terrain.Get("data").AsGodotObject().Call("import_images", images,
            new Vector3(p.Area.GodotOriginX, 0f, p.Area.GodotOriginZ), NoHeightOffset, UnitHeightScale);
        return terrain;
    }

    public static void Follow(Node3D terrain, Camera3D camera) => terrain.Call("set_camera", camera);

    private static void AddTextures(GodotObject assets, Prepared p)
    {
        var layers = p.Descriptor.Layers;
        for (int i = 0; i < layers.Length; i++)
        {
            var l = layers[i];
            var t = ClassDB.Instantiate(TextureClass).AsGodotObject();
            t.Set("name", l.Name);
            t.Set("albedo_texture", ImageTexture.CreateFromImage(p.Albedo[i]));
            t.Set("normal_texture", ImageTexture.CreateFromImage(p.Normal[i]));
            t.Set("uv_scale", 1f / l.MetresPerRepeat);
            t.Set("albedo_color", l.Tint);
            t.Set("normal_depth", l.NormalDepth);
            t.Set("roughness", l.Roughness);
            t.Set("detiling_rotation", l.DetileRotation);
            t.Set("detiling_shift", l.DetileShift);
            assets.Call("set_texture", i, t);
        }
    }

    private static Variant ShaderValue(KoTerrain3D.ShaderParam sp) => sp.Flag is { } flag
        ? flag
        : sp.Numbers.Length switch
        {
            1 => sp.Numbers[0],
            2 => new Vector2(sp.Numbers[0], sp.Numbers[1]),
            3 => new Color(sp.Numbers[0], sp.Numbers[1], sp.Numbers[2]),
            _ => new Color(sp.Numbers[0], sp.Numbers[1], sp.Numbers[2], sp.Numbers[3]),
        };

    private static Image RfImage(System.Array values, int side)
    {
        var bytes = new byte[System.Buffer.ByteLength(values)];
        System.Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        return Image.CreateFromData(side, side, false, Image.Format.Rf, bytes);
    }

    private static byte[]? LoadRgba(string path, int size)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) return null;
        var img = new Image();
        if (img.LoadPngFromBuffer(f.GetBuffer((long)f.GetLength())) != Error.Ok ||
            img.GetFormat() != Image.Format.Rgba8 || img.GetWidth() != size || img.GetHeight() != size)
            return null;
        return img.GetData();
    }

    private static Image? LoadDds(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) return null;
        var img = new Image();
        return img.LoadDdsFromBuffer(f.GetBuffer((long)f.GetLength())) == Error.Ok ? img : null;
    }
}
