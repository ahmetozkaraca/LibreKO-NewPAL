using Godot;

namespace LibreKO;

public static class RuntimeTexture
{
    public static ImageTexture? LoadPng(string resPath, bool mipmaps = false)
    {
        using var file = Godot.FileAccess.Open(resPath, Godot.FileAccess.ModeFlags.Read);
        if (file == null) return null;
        var img = new Image();
        if (img.LoadPngFromBuffer(file.GetBuffer((long)file.GetLength())) != Error.Ok) return null;
        if (mipmaps) img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
