using FileAccess = Godot.FileAccess;
using Godot;

namespace LibreKO;

public sealed class KoGroundTex
{
    private const int Channels = 4;

    public int MapSize;
    public int TileCount;
    public int TilePx;
    public byte[] Atlas = System.Array.Empty<byte>();
    public byte[] Splat = System.Array.Empty<byte>();
    public byte[][] LayerMips = System.Array.Empty<byte[]>();

    public static KoGroundTex? LoadPng(string stem)
    {
        string root = $"res://assets/terrain/{stem}";
        using var sf = FileAccess.Open($"{root}/splat.png", FileAccess.ModeFlags.Read);
        if (sf == null) return null;

        var simg = new Image();
        if (simg.LoadPngFromBuffer(sf.GetBuffer((long)sf.GetLength())) != Error.Ok ||
            simg.GetFormat() != Image.Format.Rgba8)
            return null;

        int n = simg.GetWidth();
        if (n < 2 || simg.GetHeight() != n) return null;
        byte[] splat = simg.GetData();
        if (splat.Length < n * n * Channels) return null;

        using var tf = FileAccess.Open($"{root}/tiles.png", FileAccess.ModeFlags.Read);
        if (tf == null) return null;

        var timg = new Image();
        if (timg.LoadPngFromBuffer(tf.GetBuffer((long)tf.GetLength())) != Error.Ok ||
            timg.GetFormat() != Image.Format.Rgba8)
            return null;

        int px = timg.GetWidth();
        if (px <= 0 || timg.GetHeight() % px != 0) return null;
        int count = timg.GetHeight() / px;
        if (count <= 0) return null;

        return new KoGroundTex
        {
            MapSize = n,
            TileCount = count,
            TilePx = px,
            Atlas = timg.GetData(),
            Splat = splat,
        };
    }

    public static bool IsPowerOfTwo(int size) => size > 0 && (size & (size - 1)) == 0;

    public static int MipChainBytes(int size)
    {
        int total = 0;
        for (int s = size; ; s >>= 1)
        {
            total += s * s * Channels;
            if (s == 1) return total;
        }
    }

    public static byte[] MipChain(byte[] atlas, int offset, int size)
    {
        var chain = new byte[MipChainBytes(size)];
        System.Buffer.BlockCopy(atlas, offset, chain, 0, size * size * Channels);
        int src = 0, dst = size * size * Channels;
        for (int s = size; s > 1; s >>= 1)
        {
            int half = s >> 1;
            for (int y = 0; y < half; y++)
                for (int x = 0; x < half; x++)
                {
                    int a = src + ((2 * y) * s + 2 * x) * Channels;
                    int b = a + Channels;
                    int c = a + s * Channels;
                    int d = c + Channels;
                    int o = dst + (y * half + x) * Channels;
                    for (int ch = 0; ch < Channels; ch++)
                        chain[o + ch] = (byte)((chain[a + ch] + chain[b + ch] + chain[c + ch] + chain[d + ch] + 2) >> 2);
                }
            src = dst;
            dst += half * half * Channels;
        }
        return chain;
    }

    public void BuildMips()
    {
        if (!IsPowerOfTwo(TilePx)) return;
        int layerBytes = TilePx * TilePx * Channels;
        var mips = new byte[TileCount][];
        for (int i = 0; i < TileCount; i++)
            mips[i] = MipChain(Atlas, i * layerBytes, TilePx);
        LayerMips = mips;
    }

    public Texture2DArray BuildTextureArray()
    {
        var images = new Godot.Collections.Array<Image>();
        int layerBytes = TilePx * TilePx * Channels;
        bool premipped = LayerMips.Length == TileCount;
        for (int i = 0; i < TileCount; i++)
        {
            Image img;
            if (premipped)
            {
                img = Image.CreateFromData(TilePx, TilePx, true, Image.Format.Rgba8, LayerMips[i]);
            }
            else
            {
                var slice = new byte[layerBytes];
                System.Buffer.BlockCopy(Atlas, i * layerBytes, slice, 0, layerBytes);
                img = Image.CreateFromData(TilePx, TilePx, false, Image.Format.Rgba8, slice);
                img.GenerateMipmaps();
            }
            images.Add(img);
        }

        var array = new Texture2DArray();
        array.CreateFromImages(images);
        return array;
    }

    public ImageTexture BuildSplatTexture() =>
        ImageTexture.CreateFromImage(Image.CreateFromData(MapSize, MapSize, false, Image.Format.Rgba8, Splat));
}
