using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Godot;

namespace LibreKO.Crowd;

public readonly record struct BakedClip(string Name, int First, int Frames);

public readonly record struct FramePick(int Frame, int Next, float Blend);

public sealed class BakedModel
{
    public const float FramesPerSecond = 30f;
    public const int FormatVersion = 1;

    private const uint Magic = 0x4B4F4342;

    private readonly Dictionary<string, int> _clipIndex = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _boneIndex = new(StringComparer.Ordinal);

    public BakedModel(string[] boneNames, int[] parents, IReadOnlyList<BakedClip> clips, float[] globals)
    {
        if (boneNames.Length != parents.Length) throw new ArgumentException("bone names and parents differ in length");
        BoneNames = boneNames;
        Parents = parents;
        Clips = clips;
        Globals = globals;
        FrameCount = clips.Count == 0 ? 0 : clips[^1].First + clips[^1].Frames;
        if (globals.Length != FrameCount * BoneCount * BonePose.FloatsPerMatrix)
            throw new ArgumentException("pose data does not match the clip table");
        for (int i = 0; i < clips.Count; i++) _clipIndex[clips[i].Name] = i;
        for (int i = 0; i < boneNames.Length; i++) _boneIndex.TryAdd(boneNames[i], i);
    }

    public string[] BoneNames { get; }
    public int[] Parents { get; }
    public IReadOnlyList<BakedClip> Clips { get; }
    public float[] Globals { get; }
    public int BoneCount => BoneNames.Length;
    public int FrameCount { get; }

    public static int FramesFor(double length) =>
        (int)Math.Floor(Math.Max(0.0, length) * FramesPerSecond + 1e-4) + 1;

    public int ClipIndex(string name) => _clipIndex.TryGetValue(name, out int i) ? i : -1;

    public int BoneIndex(string name) => _boneIndex.TryGetValue(name, out int i) ? i : -1;

    public FramePick Pick(int clip, double time, double length, bool loops)
    {
        var c = Clips[clip];
        if (c.Frames <= 1) return new FramePick(c.First, c.First, 0f);
        double t = time;
        if (loops && length > 0) t %= length;
        if (t < 0) t = 0;
        double f = Math.Min(t, length) * FramesPerSecond;
        int last = c.Frames - 1;
        int whole = (int)Math.Floor(f);
        if (whole >= last) return new FramePick(c.First + last, c.First + last, 0f);
        return new FramePick(c.First + whole, c.First + whole + 1, (float)(f - whole));
    }

    public Transform3D BoneGlobal(int frame, int bone) =>
        BonePose.Read(Globals.AsSpan((frame * BoneCount + bone) * BonePose.FloatsPerMatrix, BonePose.FloatsPerMatrix));

    public void Write(Stream stream, uint key)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write(FormatVersion);
        w.Write(key);
        w.Write(BoneCount);
        for (int i = 0; i < BoneCount; i++)
        {
            w.Write(BoneNames[i]);
            w.Write(Parents[i]);
        }
        w.Write(Clips.Count);
        foreach (var clip in Clips)
        {
            w.Write(clip.Name);
            w.Write(clip.First);
            w.Write(clip.Frames);
        }
        w.Write(Globals.Length);
        w.Write(MemoryMarshal.AsBytes(Globals.AsSpan()));
    }

    public static BakedModel? Read(Stream stream, uint key)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (r.ReadUInt32() != Magic || r.ReadInt32() != FormatVersion || r.ReadUInt32() != key) return null;
            int bones = r.ReadInt32();
            var names = new string[bones];
            var parents = new int[bones];
            for (int i = 0; i < bones; i++)
            {
                names[i] = r.ReadString();
                parents[i] = r.ReadInt32();
            }
            int clipCount = r.ReadInt32();
            var clips = new BakedClip[clipCount];
            for (int i = 0; i < clipCount; i++) clips[i] = new BakedClip(r.ReadString(), r.ReadInt32(), r.ReadInt32());
            int floats = r.ReadInt32();
            var globals = new float[floats];
            r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(globals.AsSpan()));
            return new BakedModel(names, parents, clips, globals);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException)
        {
            return null;
        }
    }
}
