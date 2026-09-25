using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class PlateBatch : Node3D
{
    private const string TextShader = "plate_text";
    private const string BarShader = "plate_bar";
    private const int LatePriority = 1000;
    private const int PollsPerFrame = 8;
    private const int PollEveryFrames = 10;
    private const float BoundsExtent = 1e6f;
    private const float HpBarLift = 0.18f;
    private static readonly Vector2 HpBarSize = new(0.9f, 0.075f);
    private static readonly Color HpBarBack = new(0f, 0f, 0f, 0.55f);
    private static readonly Color HpBarFill = new(0.85f, 0.16f, 0.14f);
    private static readonly StringName AtlasParam = "atlas";
    private static readonly StringName PixelSizeParam = "pixel_size";
    private static readonly StringName BackColorParam = "back_color";
    private static readonly StringName FillColorParam = "fill_color";

    private static PlateBatch? _instance;

    private readonly List<Plate> _polled = new();
    private readonly List<Plate> _queued = new();
    private readonly PlateBuffer _text = new();
    private readonly PlateBuffer _bars = new();
    private readonly MultiMesh _textMesh;
    private readonly MultiMesh _barMesh;
    private readonly PlateAtlas _atlas;
    private Plate?[] _order = new Plate?[PlateBuffer.InitialCapacity];
    private float[] _depth = new float[PlateBuffer.InitialCapacity];
    private int _serial;
    private int _pollCursor;
    private int _textAllocated;
    private int _barAllocated;
    private int _textShown = -1;
    private int _barShown = -1;

    public PlateBatch()
    {
        ProcessPriority = LatePriority;
        _atlas = new PlateAtlas(this);
        var textMaterial = Shaders.Material(TextShader);
        textMaterial.RenderPriority = NamePlate.StackPriority;
        textMaterial.SetShaderParameter(AtlasParam, _atlas.Texture);
        textMaterial.SetShaderParameter(PixelSizeParam, NamePlate.Pixels);
        var barMaterial = Shaders.Material(BarShader);
        barMaterial.SetShaderParameter(BackColorParam, HpBarBack);
        barMaterial.SetShaderParameter(FillColorParam, HpBarFill);
        _textMesh = Layer(textMaterial);
        _barMesh = Layer(barMaterial);
    }

    private static PlateBatch Instance
    {
        get
        {
            if (_instance != null && IsInstanceValid(_instance)) return _instance;
            _instance = new PlateBatch();
            if (Engine.GetMainLoop() is SceneTree tree)
                tree.Root.CallDeferred(Node.MethodName.AddChild, _instance);
            return _instance;
        }
    }

    internal static void Register(Plate plate)
    {
        var batch = Instance;
        if (plate.Registered) return;
        plate.Registered = true;
        plate.Parent = plate.Label.GetParent() as Node3D;
        plate.LocalY = plate.Label.Position.Y;
        if (!plate.Driven) batch._polled.Add(plate);
        plate.Title = batch._atlas.Acquire(plate.TitleText, NamePlate.SmallFontPx);
        plate.Clan = batch._atlas.Acquire(plate.ClanText, NamePlate.SmallFontPx);
        SyncName(plate);
    }

    internal static void Unregister(Plate plate)
    {
        if (!plate.Registered || _instance == null) return;
        plate.Registered = false;
        _instance._polled.Remove(plate);
        _instance.ReleaseAll(plate);
    }

    internal static void SyncName(Plate plate)
    {
        plate.Tint = plate.Label.Modulate;
        string text = plate.Label.Text;
        if (!plate.Registered || (plate.Name != null && text == plate.NameText)) return;
        var atlas = Instance._atlas;
        atlas.Release(plate.Name);
        plate.NameText = text;
        plate.Name = atlas.Acquire(text, NamePlate.FontPx);
    }

    internal static void SetTitle(Plate plate, string text)
    {
        if (text == plate.TitleText) return;
        plate.TitleText = text;
        if (!plate.Registered) return;
        var atlas = Instance._atlas;
        atlas.Release(plate.Title);
        plate.Title = atlas.Acquire(text, NamePlate.SmallFontPx);
    }

    internal static void SetClan(Plate plate, string text)
    {
        if (text == plate.ClanText) return;
        plate.ClanText = text;
        if (!plate.Registered) return;
        var atlas = Instance._atlas;
        atlas.Release(plate.Clan);
        plate.Clan = atlas.Acquire(text, NamePlate.SmallFontPx);
    }

    internal static void Drive(Plate plate, Vector3 origin, float alpha, bool showName, bool showHp)
    {
        var batch = Instance;
        if (!plate.Driven)
        {
            plate.Driven = true;
            batch._polled.Remove(plate);
        }
        showHp &= plate.Hp >= 0f;
        if ((!showName && !showHp) || alpha <= 0f || plate.QueuedSerial == batch._serial) return;
        plate.QueuedSerial = batch._serial;
        plate.Anchor = origin + new Vector3(0f, plate.LocalY, 0f);
        plate.Alpha = alpha;
        plate.ShowName = showName;
        plate.ShowHp = showHp;
        batch._queued.Add(plate);
    }

    internal static void Rescale()
    {
        if (_instance == null || !IsInstanceValid(_instance)) return;
        _instance._atlas.Rescale();
    }

    public override void _Process(double delta)
    {
        QueuePolled();
        PollQueued();
        var camera = GetViewport().GetCamera3D();
        _text.Clear();
        _bars.Clear();
        if (camera != null) Build(camera);
        _atlas.Flush();
        Upload(_textMesh, _text, ref _textAllocated, ref _textShown);
        Upload(_barMesh, _bars, ref _barAllocated, ref _barShown);
        _queued.Clear();
        _serial++;
    }

    private void QueuePolled()
    {
        if (!CrowdSettings.ShowOwnName) return;
        foreach (var plate in _polled)
        {
            if (plate.Parent == null || !plate.Parent.IsVisibleInTree()) continue;
            plate.QueuedSerial = _serial;
            plate.Anchor = plate.Label.GlobalPosition;
            plate.Alpha = 1f;
            plate.ShowName = true;
            plate.ShowHp = false;
            _queued.Add(plate);
        }
    }

    private void PollQueued()
    {
        if (_serial % PollEveryFrames != 0) return;
        int count = _polled.Count;
        for (int i = 0; i < Math.Min(PollsPerFrame, count); i++)
        {
            _pollCursor = (_pollCursor + 1) % count;
            SyncName(_polled[_pollCursor]);
        }
    }

    private void Build(Camera3D camera)
    {
        var viewport = GetViewport().GetVisibleRect().Size;
        var view = new ScreenProjector(camera.GetCameraTransform(), camera.GlobalTransform,
            camera.GetCameraProjection(), viewport, camera.Near);
        if (_order.Length < _queued.Count)
        {
            Array.Resize(ref _order, _queued.Count * 2);
            Array.Resize(ref _depth, _queued.Count * 2);
        }
        int n = 0;
        foreach (var plate in _queued)
        {
            if (view.IsBehind(plate.Anchor) || !PlateRules.OnScreen(view.Project(plate.Anchor), viewport)) continue;
            _order[n] = plate;
            _depth[n] = -view.Depth(plate.Anchor);
            n++;
        }
        Array.Sort(_depth, _order, 0, n);
        float line = NamePlate.LinePx;
        for (int i = 0; i < n; i++)
        {
            var plate = _order[i]!;
            if (plate.ShowHp)
                _bars.AddBar(plate.Anchor + new Vector3(0f, HpBarLift, 0f), HpBarSize, plate.Hp, plate.Alpha);
            if (!plate.ShowName) continue;
            AddText(plate.Anchor, plate.Name, 0f, new Color(plate.Tint, plate.Tint.A * plate.Alpha));
            bool hasTitle = plate.Title is { Placed: true };
            AddText(plate.Anchor, plate.Title, PlateRules.TitleLine(hasTitle) * line,
                new Color(NamePlate.TitleColor, plate.Alpha));
            AddText(plate.Anchor, plate.Clan, PlateRules.ClanLine(hasTitle, true) * line,
                new Color(NamePlate.ClanColor, plate.Alpha));
        }
        Array.Clear(_order, 0, n);
    }

    private void AddText(Vector3 anchor, PlateAtlas.Entry? entry, float offsetY, Color tint)
    {
        if (entry is not { Placed: true }) return;
        _text.AddText(anchor, entry.SizePx, new Vector2(0f, offsetY), entry.Uv, tint);
    }

    private void ReleaseAll(Plate plate)
    {
        _atlas.Release(plate.Name);
        _atlas.Release(plate.Title);
        _atlas.Release(plate.Clan);
        plate.Name = plate.Title = plate.Clan = null;
    }

    private static void Upload(MultiMesh mesh, PlateBuffer buffer, ref int allocated, ref int shown)
    {
        int capacity = PlateRules.MeshCapacity(buffer.Count, allocated);
        if (allocated != capacity)
        {
            allocated = capacity;
            mesh.InstanceCount = allocated;
            shown = -1;
        }
        if (buffer.Count > 0) RenderingServer.MultimeshSetBuffer(mesh.GetRid(), buffer.Instances(allocated));
        if (shown == buffer.Count) return;
        shown = buffer.Count;
        mesh.VisibleInstanceCount = shown;
    }

    private MultiMesh Layer(Material material)
    {
        var mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh(),
            CustomAabb = new Aabb(-Vector3.One * BoundsExtent, Vector3.One * BoundsExtent * 2f),
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        });
        return mesh;
    }
}
