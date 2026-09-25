using System;
using Godot;

namespace LibreKO;

public partial class PlateBatch : Node3D
{
    private const string TextShader = "plate_text";
    private const int LatePriority = 1000;
    private const float BoundsExtent = 1e6f;
    private static readonly StringName AtlasParam = "atlas";
    private static readonly StringName PixelSizeParam = "pixel_size";

    private static PlateBatch? _instance;

    private readonly PlateQueue<Plate> _queue = new();
    private readonly PlateBuffer _text = new();
    private readonly UploadGate _uploaded = new();
    private readonly MultiMesh _textMesh;
    private readonly PlateAtlas _atlas;
    private Plate?[] _order = new Plate?[PlateBuffer.InitialCapacity];
    private float[] _depth = new float[PlateBuffer.InitialCapacity];
    private int _textAllocated;
    private int _textShown = -1;

    public PlateBatch()
    {
        ProcessPriority = LatePriority;
        _atlas = new PlateAtlas(this);
        var textMaterial = Shaders.Material(TextShader);
        textMaterial.RenderPriority = NamePlate.StackPriority;
        textMaterial.SetShaderParameter(AtlasParam, _atlas.Texture);
        textMaterial.SetShaderParameter(PixelSizeParam, NamePlate.Pixels);
        _textMesh = Layer(textMaterial);
    }

    private static PlateBatch Instance
    {
        get
        {
            if (_instance != null) return _instance;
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
        plate.LocalY = plate.Label.Position.Y;
        plate.Title = batch._atlas.Acquire(plate.TitleText, NamePlate.SmallFontPx);
        plate.Clan = batch._atlas.Acquire(plate.ClanText, NamePlate.SmallFontPx);
        SyncName(plate);
    }

    internal static void Unregister(Plate plate)
    {
        if (!plate.Registered || _instance == null) return;
        plate.Registered = false;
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

    internal static void Drive(Plate plate, Vector3 origin, float alpha) =>
        DriveAt(plate, origin + new Vector3(0f, plate.LocalY, 0f), alpha);

    internal static void DriveAt(Plate plate, Vector3 anchor, float alpha)
    {
        if (!Instance._queue.Offer(plate, alpha)) return;
        plate.Anchor = anchor;
        plate.Alpha = alpha;
    }

    public override void _Notification(int what)
    {
        if (what != NotificationPredelete) return;
        _atlas.Detach();
        if (_instance == this) _instance = null;
    }

    internal static void Rescale()
    {
        if (_instance == null) return;
        _instance._atlas.Rescale();
    }

    public override void _Process(double delta)
    {
        _atlas.Settle();
        var camera = GetViewport().GetCamera3D();
        _text.Clear();
        if (camera != null) Build(camera);
        _atlas.Flush();
        Upload();
        _queue.EndFrame();
    }

    private void Build(Camera3D camera)
    {
        var viewport = GetViewport().GetVisibleRect().Size;
        var view = new ScreenProjector(camera.GetCameraTransform(), camera.GlobalTransform,
            camera.GetCameraProjection(), viewport, camera.Near);
        int queued = _queue.Count;
        if (_order.Length < queued)
        {
            Array.Resize(ref _order, queued * 2);
            Array.Resize(ref _depth, queued * 2);
        }
        int n = 0;
        for (int i = 0; i < queued; i++)
        {
            var plate = _queue[i];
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
        if (entry is not { Placed: true, Ready: true }) return;
        _text.AddText(anchor, entry.SizePx, new Vector2(0f, offsetY), entry.Uv, tint);
    }

    private void ReleaseAll(Plate plate)
    {
        _atlas.Release(plate.Name);
        _atlas.Release(plate.Title);
        _atlas.Release(plate.Clan);
        plate.Name = plate.Title = plate.Clan = null;
    }

    private void Upload()
    {
        int capacity = PlateRules.MeshCapacity(_text.Count, _textAllocated);
        if (_textAllocated != capacity)
        {
            _textAllocated = capacity;
            _textMesh.InstanceCount = capacity;
            _textShown = -1;
            _uploaded.Invalidate();
        }
        if (_text.Count > 0 && _uploaded.Changed(_text.Instances(_text.Count)))
            RenderingServer.MultimeshSetBuffer(_textMesh.GetRid(), _text.Instances(_textAllocated));
        if (_textShown == _text.Count) return;
        _textShown = _text.Count;
        _textMesh.VisibleInstanceCount = _textShown;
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
