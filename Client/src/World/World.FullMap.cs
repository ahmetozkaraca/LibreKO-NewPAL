using System.Collections.Generic;
using Godot;
using LibreKO.Network;

namespace LibreKO;

public partial class World
{
    private CanvasLayer _fullMapLayer = null!;
    private bool _fullMapShown;
    private FullMapView _fullMapView = null!;
    private Label _fullMapTitle = null!;

    private void BuildFullMap()
    {
        _fullMapLayer = new CanvasLayer { Layer = 80, Visible = false };
        AddChild(_fullMapLayer);

        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.04f, 0.82f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        dim.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: true }) ToggleFullMap(); };
        _fullMapLayer.AddChild(dim);

        _fullMapView = new FullMapView { MouseFilter = Control.MouseFilterEnum.Ignore };
        _fullMapView.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _fullMapLayer.AddChild(_fullMapView);

        _fullMapTitle = UiTheme.Heading(28, "Map");
        _fullMapTitle.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _fullMapTitle.OffsetTop = 14; _fullMapTitle.OffsetBottom = 56;
        _fullMapTitle.AddThemeConstantOverride("outline_size", 6);
        _fullMapTitle.MouseFilter = Control.MouseFilterEnum.Ignore;
        _fullMapLayer.AddChild(_fullMapTitle);

        var close = UiTheme.IconButton("✕", "Close map (M)");
        close.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        close.OffsetLeft = -52; close.OffsetTop = 16; close.OffsetRight = -18; close.OffsetBottom = 50;
        close.Pressed += ToggleFullMap;
        _fullMapLayer.AddChild(close);

        var hint = UiTheme.Text("M or Esc to close", 13, UiTheme.TextDim, HorizontalAlignment.Center);
        hint.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        hint.OffsetTop = -34; hint.OffsetBottom = -12;
        hint.MouseFilter = Control.MouseFilterEnum.Ignore;
        _fullMapLayer.AddChild(hint);
    }

    private void ToggleFullMap()
    {
        _fullMapShown = !_fullMapShown;
        _fullMapLayer.Visible = _fullMapShown;
        if (_fullMapShown)
        {
            _fullMapTitle.Text = MapName(_zone);
            _fullMapView.SetMap(_miniMap?.MapTexture, _miniMap?.MapExtent ?? 0f);
            UpdateMiniMap();
            UpdateFullMap();
        }
    }

    private void UpdateFullMap()
    {
        if (!_fullMapShown) return;
        float heading = Coord.KoHeading(Mathf.Sin(_camYaw), -Mathf.Cos(_camYaw));
        _fullMapView.SetView(_myKoX, _myKoZ, heading, _blipScratch);
    }

    private sealed partial class FullMapView : Control
    {
        private const float FrameMargin = 56f;
        private const float FrameWidth = 2.5f;
        private const float BlipScale = 1.4f;
        private const float BlipGrow = 1.5f;
        private const float BlipOutline = 1.5f;
        private const float RingGap = 1.5f;
        private const float RingWidth = 2.5f;
        private const float ArrowTip = 14f;
        private const float ArrowWing = 9f;
        private const float ArrowNotch = 4f;
        private const float ArrowOutline = 2f;
        private const float ArrowOutlineAlpha = 0.85f;
        private static readonly Color EmptyMap = new(0.06f, 0.07f, 0.09f);

        private readonly BlipPacker _packer = new();
        private readonly BlipLayer _layer = new();
        private readonly HeadingArrow _arrow =
            new(ArrowTip, ArrowWing, ArrowNotch, ArrowOutline, ArrowOutlineAlpha);
        private Texture2D? _tex;
        private float _extent;

        public FullMapView()
        {
            AddChild(_layer);
            AddChild(_arrow);
            Resized += QueueRedraw;
        }

        public void SetMap(Texture2D? tex, float extent) { _tex = tex; _extent = extent; QueueRedraw(); }

        private float Side => Mathf.Min(Size.X, Size.Y) - FrameMargin;

        private Vector2 Origin => (Size - new Vector2(Side, Side)) * 0.5f;

        public void SetView(float koX, float koZ, float heading, IReadOnlyList<MiniMap.Blip> blips)
        {
            float side = Side;
            bool shown = side > 0f && _extent > 0f;
            _layer.Visible = shown;
            _arrow.Visible = shown;
            if (!shown) return;
            var origin = Origin;
            float scale = side / _extent;
            Vector2 ToPx(float x, float z) => origin + new Vector2(x * scale, side - z * scale);

            _packer.Clear();
            for (int i = 0; i < blips.Count; i++)
            {
                var b = blips[i];
                if (!b.Hollow)
                    _packer.AddDisc(ToPx(b.X, b.Z), (b.Radius + BlipGrow) * BlipScale, b.Color, BlipOutline);
            }
            for (int i = 0; i < blips.Count; i++)
            {
                var b = blips[i];
                if (b.Hollow)
                    _packer.AddRing(ToPx(b.X, b.Z), (b.Radius + BlipGrow) * BlipScale + RingGap, b.Color, RingWidth);
            }
            _layer.Show(_packer);
            _arrow.Point(ToPx(koX, koZ), heading);
        }

        public override void _Draw()
        {
            float side = Side;
            if (side <= 0f) return;
            var rect = new Rect2(Origin, new Vector2(side, side));
            if (_tex != null)
                DrawTextureRect(_tex, rect, false);
            else
                DrawRect(rect, EmptyMap);
            DrawRect(rect, new Color(UiTheme.Gold, 0.85f), false, FrameWidth);
        }
    }
}
