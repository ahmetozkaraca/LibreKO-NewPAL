using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace LibreKO;

internal sealed class PlateAtlas
{
    public const int Size = 2048;
    private const int Pad = NamePlate.OutlinePx + 1;
    private const string ClearShader = "plate_clear";

    public sealed class Entry
    {
        public Entry(string text, int basePx, Rid clear, Rid item)
        {
            Text = text;
            BasePx = basePx;
            Clear = clear;
            Item = item;
        }

        public string Text { get; }
        public int BasePx { get; }
        public Rid Clear { get; }
        public Rid Item { get; }
        public int Refs;
        public bool Placed;
        public bool Ready;
        public Rect2I Cell;
        public Vector2 SizePx;
        public Rect2 Uv;
    }

    private readonly SubViewport _viewport;
    private readonly Node2D _root;
    private readonly ShaderMaterial _clearMaterial;
    private readonly Dictionary<(string Text, int BasePx), Entry> _entries = new();
    private readonly AtlasBatches<Entry> _batches = new();
    private readonly Action<Entry> _hide;
    private PlateAtlasLayout _layout;
    private long _drawn;

    public PlateAtlas(Node owner)
    {
        _viewport = new SubViewport
        {
            Size = new Vector2I(Size, Size),
            TransparentBg = true,
            Disable3D = true,
            GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            RenderTargetClearMode = SubViewport.ClearMode.Once,
        };
        _root = new Node2D();
        _viewport.AddChild(_root);
        owner.AddChild(_viewport);
        _clearMaterial = Shaders.Material(ClearShader);
        _layout = NewLayout();
        _hide = Hide;
        RenderingServer.FramePostDraw += CountDraw;
    }

    public Texture2D Texture => _viewport.GetTexture();

    public int Version { get; private set; }

    public Entry? Acquire(string text, int basePx)
    {
        if (text.Length == 0) return null;
        if (!_entries.TryGetValue((text, basePx), out var entry))
        {
            var parent = _root.GetCanvasItem();
            var clear = RenderingServer.CanvasItemCreate();
            RenderingServer.CanvasItemSetParent(clear, parent);
            RenderingServer.CanvasItemSetMaterial(clear, _clearMaterial.GetRid());
            var item = RenderingServer.CanvasItemCreate();
            RenderingServer.CanvasItemSetParent(item, parent);
            entry = new Entry(text, basePx, clear, item);
            _entries[(text, basePx)] = entry;
            Place(entry);
        }
        entry.Refs++;
        return entry;
    }

    public void Release(Entry? entry)
    {
        if (entry == null || --entry.Refs > 0) return;
        _entries.Remove((entry.Text, entry.BasePx));
        _batches.Forget(entry);
        if (entry.Placed) _layout.Free(entry.Cell);
        RenderingServer.FreeRid(entry.Item);
        RenderingServer.FreeRid(entry.Clear);
    }

    public void Rescale()
    {
        _layout = NewLayout();
        _batches.Clear();
        _viewport.RenderTargetClearMode = SubViewport.ClearMode.Once;
        foreach (var entry in _entries.Values) Place(entry);
    }

    public void Settle() => _batches.Settle(Interlocked.Read(ref _drawn), _hide);

    public void Flush()
    {
        if (_batches.Launch(Interlocked.Read(ref _drawn)))
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    public void Detach() => RenderingServer.FramePostDraw -= CountDraw;

    private void CountDraw() => Interlocked.Increment(ref _drawn);

    private void Hide(Entry entry)
    {
        Version++;
        RenderingServer.CanvasItemSetVisible(entry.Clear, false);
        RenderingServer.CanvasItemSetVisible(entry.Item, false);
        entry.Ready = true;
    }

    private static PlateAtlasLayout NewLayout()
    {
        var font = ThemeDB.FallbackFont;
        int rowHeight = Even(Mathf.CeilToInt(font.GetHeight(NamePlate.Scaled(NamePlate.FontPx))) + Pad * 2);
        return new PlateAtlasLayout(Size, Size, rowHeight);
    }

    private void Place(Entry entry)
    {
        var font = ThemeDB.FallbackFont;
        int px = NamePlate.Scaled(entry.BasePx);
        var text = font.GetStringSize(entry.Text, HorizontalAlignment.Left, -1, px);
        int width = Even(Mathf.CeilToInt(text.X) + Pad * 2);
        int height = Even(Mathf.CeilToInt(font.GetHeight(px)) + Pad * 2);
        RenderingServer.CanvasItemClear(entry.Clear);
        RenderingServer.CanvasItemClear(entry.Item);
        entry.Ready = false;
        Version++;
        entry.Placed = height <= _layout.RowHeight && _layout.TryAllocate(width, out entry.Cell);
        if (!entry.Placed) return;
        entry.SizePx = new Vector2(width, height);
        entry.Uv = new Rect2((Vector2)entry.Cell.Position / Size, entry.SizePx / Size);
        var at = new Transform2D(0f, entry.Cell.Position);
        RenderingServer.CanvasItemSetTransform(entry.Clear, at);
        RenderingServer.CanvasItemAddRect(entry.Clear, new Rect2(Vector2.Zero, entry.Cell.Size), Colors.White);
        RenderingServer.CanvasItemSetVisible(entry.Clear, true);
        RenderingServer.CanvasItemSetTransform(entry.Item, at);
        var baseline = new Vector2(Pad, Pad + font.GetAscent(px));
        font.DrawStringOutline(entry.Item, baseline, entry.Text, HorizontalAlignment.Left, -1, px,
            NamePlate.OutlinePx, Colors.Black);
        font.DrawString(entry.Item, baseline, entry.Text, HorizontalAlignment.Left, -1, px, Colors.White);
        RenderingServer.CanvasItemSetVisible(entry.Item, true);
        _batches.Queue(entry);
    }

    private static int Even(int value) => value + (value & 1);
}
