using System;
using Godot;

namespace LibreKO;

public partial class PlateBatch : Node3D
{
    private const string TextShader = "plate_text";
    private const int LatePriority = 1000;
    private const float BoundsExtent = 1e6f;
    private static readonly StringName AtlasParam = "atlas";
    private static readonly StringName AnchorsParam = "anchors";
    private static readonly StringName PixelSizeParam = "pixel_size";
    private static readonly StringName NearParam = "camera_near";

    private static PlateBatch? _instance;

    private readonly PlateAnchors _anchors = new();
    private readonly PlateBuffer _text = new();
    private readonly UploadGate _uploaded = new();
    private readonly MultiMesh _textMesh;
    private readonly ShaderMaterial _textMaterial;
    private readonly PlateAtlas _atlas;
    private Plate?[] _bySlot = new Plate?[PlateAnchors.RowSlots];
    private Image _anchorImage = null!;
    private ImageTexture _anchorTexture = null!;
    private int _anchorRows;
    private int _textAllocated;
    private int _atlasVersion = -1;
    private bool _linesDirty;
    private float _near = -1f;

    public PlateBatch()
    {
        ProcessPriority = LatePriority;
        _atlas = new PlateAtlas(this);
        _textMaterial = Shaders.Material(TextShader);
        _textMaterial.RenderPriority = NamePlate.StackPriority;
        _textMaterial.SetShaderParameter(AtlasParam, _atlas.Texture);
        _textMaterial.SetShaderParameter(PixelSizeParam, NamePlate.Pixels);
        CreateAnchorTexture();
        _textMesh = Layer(_textMaterial);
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
        plate.Slot = batch._anchors.Allocate();
        if (plate.Slot >= batch._bySlot.Length) Array.Resize(ref batch._bySlot, batch._anchors.Capacity);
        batch._bySlot[plate.Slot] = plate;
        plate.Title = batch._atlas.Acquire(plate.TitleText, NamePlate.SmallFontPx);
        plate.Clan = batch._atlas.Acquire(plate.ClanText, NamePlate.SmallFontPx);
        batch._linesDirty = true;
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
        var tint = plate.Label.Modulate;
        if (tint != plate.Tint)
        {
            plate.Tint = tint;
            if (plate.Registered) Instance._linesDirty = true;
        }
        string text = plate.Label.Text;
        if (!plate.Registered || (plate.Name != null && text == plate.NameText)) return;
        var batch = Instance;
        batch._atlas.Release(plate.Name);
        plate.NameText = text;
        plate.Name = batch._atlas.Acquire(text, NamePlate.FontPx);
        batch._linesDirty = true;
    }

    internal static void SetTitle(Plate plate, string text)
    {
        if (text == plate.TitleText) return;
        plate.TitleText = text;
        if (!plate.Registered) return;
        var batch = Instance;
        batch._atlas.Release(plate.Title);
        plate.Title = batch._atlas.Acquire(text, NamePlate.SmallFontPx);
        batch._linesDirty = true;
    }

    internal static void SetClan(Plate plate, string text)
    {
        if (text == plate.ClanText) return;
        plate.ClanText = text;
        if (!plate.Registered) return;
        var batch = Instance;
        batch._atlas.Release(plate.Clan);
        plate.Clan = batch._atlas.Acquire(text, NamePlate.SmallFontPx);
        batch._linesDirty = true;
    }

    internal static void Drive(Plate plate, Vector3 origin, float alpha) =>
        DriveAt(plate, origin + new Vector3(0f, plate.LocalY, 0f), alpha);

    internal static void DriveAt(Plate plate, Vector3 anchor, float alpha) =>
        _instance?._anchors.Drive(plate.Slot, anchor, alpha);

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
        _instance._linesDirty = true;
    }

    public override void _Process(double delta)
    {
        using var scope = Perf.Measure(Perf.Section.PlateFrame);
        _atlas.Settle();
        if (_atlas.Version != _atlasVersion)
        {
            _atlasVersion = _atlas.Version;
            _linesDirty = true;
        }
        if (_linesDirty) RebuildLines();
        _atlas.Flush();
        UploadAnchors();
        SyncNear();
        _anchors.EndFrame();
    }

    private void RebuildLines()
    {
        _linesDirty = false;
        _text.Clear();
        float line = NamePlate.LinePx;
        var title = new Color(NamePlate.TitleColor, 1f);
        var clan = new Color(NamePlate.ClanColor, 1f);
        for (int slot = 0; slot < _anchors.Used; slot++)
        {
            var plate = _bySlot[slot];
            if (plate == null) continue;
            AddText(slot, plate.Name, 0f, plate.Tint);
            bool hasTitle = plate.Title is { Placed: true };
            AddText(slot, plate.Title, PlateRules.TitleLine(hasTitle) * line, title);
            AddText(slot, plate.Clan, PlateRules.ClanLine(hasTitle, true) * line, clan);
        }
        int capacity = PlateRules.MeshCapacity(_text.Count, _textAllocated);
        if (_textAllocated != capacity)
        {
            _textAllocated = capacity;
            _textMesh.InstanceCount = capacity;
        }
        if (_textAllocated > 0)
            RenderingServer.MultimeshSetBuffer(_textMesh.GetRid(), _text.Instances(_textAllocated));
        _textMesh.VisibleInstanceCount = _text.Count;
    }

    private void AddText(int slot, PlateAtlas.Entry? entry, float offsetY, Color tint)
    {
        if (entry is not { Placed: true, Ready: true }) return;
        _text.AddText(slot, entry.SizePx, new Vector2(0f, offsetY), entry.Uv, tint);
    }

    private void UploadAnchors()
    {
        if (_anchors.Rows != _anchorRows)
        {
            CreateAnchorTexture();
            return;
        }
        if (!_uploaded.Changed(_anchors.Values)) return;
        _anchorImage.SetData(PlateAnchors.RowSlots, _anchorRows, false, Image.Format.Rgbaf, _anchors.Bytes);
        _anchorTexture.Update(_anchorImage);
    }

    private void CreateAnchorTexture()
    {
        _anchorRows = _anchors.Rows;
        _anchorImage = Image.CreateFromData(PlateAnchors.RowSlots, _anchorRows, false, Image.Format.Rgbaf, _anchors.Bytes);
        _anchorTexture = ImageTexture.CreateFromImage(_anchorImage);
        _textMaterial.SetShaderParameter(AnchorsParam, _anchorTexture);
        _uploaded.Invalidate();
        _uploaded.Changed(_anchors.Values);
    }

    private void SyncNear()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || camera.Near == _near) return;
        _near = camera.Near;
        _textMaterial.SetShaderParameter(NearParam, _near);
    }

    private void ReleaseAll(Plate plate)
    {
        _atlas.Release(plate.Name);
        _atlas.Release(plate.Title);
        _atlas.Release(plate.Clan);
        plate.Name = plate.Title = plate.Clan = null;
        _anchors.Free(plate.Slot);
        _bySlot[plate.Slot] = null;
        plate.Slot = -1;
        _linesDirty = true;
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
