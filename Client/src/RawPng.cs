using Godot;

namespace LibreKO;

internal static class RawPng
{
    public static ImageTexture? Load(string path, bool mipmaps)
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (file == null) return null;
        var image = new Image();
        if (image.LoadPngFromBuffer(file.GetBuffer((long)file.GetLength())) != Error.Ok) return null;
        if (mipmaps) image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
