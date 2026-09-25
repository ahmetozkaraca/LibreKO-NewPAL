using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal sealed class PlateAtlas
{
    public const int Size = 2048;
    private const int Pad = NamePlate.OutlinePx + 1;

    public sealed class Entry
    {
        public Entry(string text, int basePx, Rid item)
        {
            Text = text;
            BasePx = basePx;
            Item = item;
        }

        public string Text { get; }
        public int BasePx { get; }
        public Rid Item { get; }
        public int Refs;
        public bool Placed;
        public Rect2I Cell;
        public Vector2 SizePx;
        public Rect2 Uv;
    }

    private readonly SubViewport _viewport;
    private readonly Node2D _root;
    private readonly Dictionary<(string Text, int BasePx), Entry> _entries = new();
    private PlateAtlasLayout _layout;
    private bool _dirty;

    public PlateAtlas(Node owner)
    {
        _viewport = new SubViewport
        {
            Size = new Vector2I(Size, Size),
            TransparentBg = true,
            Disable3D = true,
            GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        _root = new Node2D();
        _viewport.AddChild(_root);
        owner.AddChild(_viewport);
        _layout = NewLayout();
    }

    public Texture2D Texture => _viewport.GetTexture();

    public Entry? Acquire(string text, int basePx)
    {
        if (text.Length == 0) return null;
        if (!_entries.TryGetValue((text, basePx), out var entry))
        {
            var item = RenderingServer.CanvasItemCreate();
            RenderingServer.CanvasItemSetParent(item, _root.GetCanvasItem());
            entry = new Entry(text, basePx, item);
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
        if (entry.Placed) _layout.Free(entry.Cell);
        RenderingServer.FreeRid(entry.Item);
        _dirty = true;
    }

    public void Rescale()
    {
        _layout = NewLayout();
        foreach (var entry in _entries.Values) Place(entry);
    }

    public void Flush()
    {
        if (!_dirty) return;
        _dirty = false;
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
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
        RenderingServer.CanvasItemClear(entry.Item);
        entry.Placed = height <= _layout.RowHeight && _layout.TryAllocate(width, out entry.Cell);
        _dirty = true;
        if (!entry.Placed) return;
        entry.SizePx = new Vector2(width, height);
        entry.Uv = new Rect2((Vector2)entry.Cell.Position / Size, entry.SizePx / Size);
        RenderingServer.CanvasItemSetTransform(entry.Item, new Transform2D(0f, entry.Cell.Position));
        var baseline = new Vector2(Pad, Pad + font.GetAscent(px));
        font.DrawStringOutline(entry.Item, baseline, entry.Text, HorizontalAlignment.Left, -1, px,
            NamePlate.OutlinePx, Colors.Black);
        font.DrawString(entry.Item, baseline, entry.Text, HorizontalAlignment.Left, -1, px, Colors.White);
    }

    private static int Even(int value) => value + (value & 1);
}
