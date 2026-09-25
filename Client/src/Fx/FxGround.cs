using System;
using Godot;

namespace LibreKO;

internal static class FxGround
{
    private const int FillPerFrame = 2048;

    private static readonly StringName HeightParameter = new("fx_ground");
    private static readonly StringName WindowParameter = new("fx_ground_window");
    private static readonly FxHeightWindow Window = new();
    private static readonly byte[] Bytes = new byte[FxHeightWindow.Size * FxHeightWindow.Size * sizeof(float)];
    private static Image? _image;
    private static ImageTexture? _texture;
    private static Func<float, float, float?>? _sampler;
    private static bool _published;

    public static void Register()
    {
        _image = Image.CreateEmpty(FxHeightWindow.Size, FxHeightWindow.Size, false, Image.Format.Rf);
        Upload();
        _texture = ImageTexture.CreateFromImage(_image);
        RenderingServer.GlobalShaderParameterAdd(HeightParameter, RenderingServer.GlobalShaderParameterType.Sampler2D,
            _texture.GetRid());
        RenderingServer.GlobalShaderParameterAdd(WindowParameter, RenderingServer.GlobalShaderParameterType.Vec4,
            Vector4.Zero);
    }

    public static void Update(Vector3 eye)
    {
        var sampler = FxBillboard.GroundHeight;
        if (sampler != _sampler)
        {
            _sampler = sampler;
            Window.Reset();
            Publish(false);
        }
        if (sampler == null || _texture == null) return;
        bool moved = Window.Recentre(eye.X, eye.Z);
        int filled = Window.Fill(FillPerFrame, sampler);
        if (!moved && filled == 0 && _published) return;
        Upload();
        _texture.Update(_image);
        Publish(true);
    }

    private static void Upload()
    {
        Buffer.BlockCopy(Window.Heights, 0, Bytes, 0, Bytes.Length);
        _image!.SetData(FxHeightWindow.Size, FxHeightWindow.Size, false, Image.Format.Rf, Bytes);
    }

    private static void Publish(bool active)
    {
        _published = active;
        RenderingServer.GlobalShaderParameterSet(WindowParameter, active
            ? new Vector4(Window.OriginX, Window.OriginZ, FxHeightWindow.CellSize, FxHeightWindow.Size)
            : Vector4.Zero);
    }
}
