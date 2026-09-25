using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Godot;

namespace LibreKO.Crowd;

public sealed class RigSource
{
    public required string[] BoneNames { get; init; }
    public required int[] Parents { get; init; }
    public required Transform3D[] Rests { get; init; }
    public required List<(string Name, Animation Clip)> Clips { get; init; }
}

public static class CrowdBaker
{
    public const string CacheDir = "user://crowd";
    public const int MaxTextureRows = 16384;
    public const int TexelsPerBone = 3;
    public const int BindRows = 4;

    private const string CacheExtension = ".bake";

    public static RigSource Extract(Skeleton3D skeleton, AnimationLibrary library, IEnumerable<string> clipNames)
    {
        int count = skeleton.GetBoneCount();
        var names = new string[count];
        var parents = new int[count];
        var rests = new Transform3D[count];
        for (int i = 0; i < count; i++)
        {
            names[i] = skeleton.GetBoneName(i);
            parents[i] = skeleton.GetBoneParent(i);
            rests[i] = skeleton.GetBoneRest(i);
        }
        var clips = new List<(string, Animation)>();
        foreach (string name in clipNames)
            if (library.HasAnimation(name)) clips.Add((name, library.GetAnimation(name)));
        return new RigSource { BoneNames = names, Parents = parents, Rests = rests, Clips = clips };
    }

    public static RigSource Detached(RigSource source)
    {
        var clips = new List<(string Name, Animation Clip)>(source.Clips.Count);
        foreach (var (name, clip) in source.Clips) clips.Add((name, (Animation)clip.Duplicate()));
        return new RigSource { BoneNames = source.BoneNames, Parents = source.Parents, Rests = source.Rests, Clips = clips };
    }

    public static uint CacheKey(string scenePath, RigSource source)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(scenePath).Append('|').Append(Godot.FileAccess.GetModifiedTime(scenePath)).Append('|')
          .Append(BakedModel.FormatVersion);
        foreach (string bone in source.BoneNames) sb.Append('|').Append(bone);
        foreach (var (name, clip) in source.Clips)
            sb.Append('|').Append(name).Append(':').Append(clip.Length.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
              .Append(':').Append(clip.GetTrackCount());
        return LibreKO.Network.Crc32.Compute(System.Text.Encoding.UTF8.GetBytes(sb.ToString()));
    }

    public static string CachePath(string scenePath) =>
        $"{CacheDir}/{scenePath.GetFile().GetBaseName()}{CacheExtension}";

    public static BakedModel? LoadCached(string scenePath, uint key)
    {
        string path = ProjectSettings.GlobalizePath(CachePath(scenePath));
        if (!File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            return BakedModel.Read(stream, key);
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static void SaveCached(string scenePath, uint key, BakedModel model)
    {
        string path = ProjectSettings.GlobalizePath(CachePath(scenePath));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            using (var stream = File.Create(temp)) model.Write(stream, key);
            File.Move(temp, path, overwrite: true);
        }
        catch (IOException ex)
        {
            GD.PushWarning($"[crowd] cannot cache {path}: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            GD.PushWarning($"[crowd] cannot cache {path}: {ex.Message}");
        }
    }

    public static BakedModel Bake(RigSource source)
    {
        int bones = source.BoneNames.Length;
        var order = BonePose.ParentsFirst(source.Parents);
        var restPos = new Vector3[bones];
        var restRot = new Quaternion[bones];
        var restScale = new Vector3[bones];
        for (int i = 0; i < bones; i++)
        {
            restPos[i] = source.Rests[i].Origin;
            restRot[i] = source.Rests[i].Basis.GetRotationQuaternion();
            restScale[i] = source.Rests[i].Basis.Scale;
        }
        var boneOf = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < bones; i++) boneOf.TryAdd(source.BoneNames[i], i);

        var clips = new List<BakedClip>(source.Clips.Count);
        int total = 0;
        foreach (var (name, clip) in source.Clips)
        {
            int frames = BakedModel.FramesFor(clip.Length);
            clips.Add(new BakedClip(name, total, frames));
            total += frames;
        }

        var globals = new float[total * bones * BonePose.FloatsPerMatrix];
        var locals = new Transform3D[bones];
        var world = new Transform3D[bones];
        var pos = new Vector3[bones];
        var rot = new Quaternion[bones];
        var scale = new Vector3[bones];
        var tracks = new List<(int Track, int Bone, Animation.TrackType Type)>();
        for (int c = 0; c < source.Clips.Count; c++)
        {
            var clip = source.Clips[c].Clip;
            tracks.Clear();
            for (int t = 0; t < clip.GetTrackCount(); t++)
            {
                var type = clip.TrackGetType(t);
                if (type is not (Animation.TrackType.Position3D or Animation.TrackType.Rotation3D or Animation.TrackType.Scale3D))
                    continue;
                if (!clip.TrackIsEnabled(t)) continue;
                var path = clip.TrackGetPath(t);
                if (path.GetSubNameCount() == 0) continue;
                if (boneOf.TryGetValue(path.GetSubName(0), out int bone)) tracks.Add((t, bone, type));
            }
            var baked = clips[c];
            for (int f = 0; f < baked.Frames; f++)
            {
                double time = Math.Min(f / (double)BakedModel.FramesPerSecond, clip.Length);
                Array.Copy(restPos, pos, bones);
                Array.Copy(restRot, rot, bones);
                Array.Copy(restScale, scale, bones);
                foreach (var (track, bone, type) in tracks)
                {
                    switch (type)
                    {
                        case Animation.TrackType.Position3D: pos[bone] = clip.PositionTrackInterpolate(track, time); break;
                        case Animation.TrackType.Rotation3D: rot[bone] = clip.RotationTrackInterpolate(track, time); break;
                        default: scale[bone] = clip.ScaleTrackInterpolate(track, time); break;
                    }
                }
                for (int b = 0; b < bones; b++) locals[b] = BonePose.Local(pos[b], rot[b], scale[b]);
                BonePose.Compose(order, source.Parents, locals, world);
                int at = (baked.First + f) * bones * BonePose.FloatsPerMatrix;
                for (int b = 0; b < bones; b++)
                    BonePose.Write(world[b], globals.AsSpan(at + b * BonePose.FloatsPerMatrix, BonePose.FloatsPerMatrix));
            }
        }
        return new BakedModel(source.BoneNames, source.Parents, clips, globals);
    }

    public static (Image Image, int RowsPerBlock) PoseImage(BakedModel model)
    {
        int rows = Math.Clamp(model.FrameCount, 1, MaxTextureRows);
        int blocks = Math.Max(1, (model.FrameCount + rows - 1) / rows);
        int rowTexels = model.BoneCount * TexelsPerBone;
        int width = blocks * rowTexels;
        int floatsPerTexel = BonePose.FloatsPerMatrix / TexelsPerBone;
        var bytes = new byte[width * rows * floatsPerTexel * sizeof(float)];
        var data = MemoryMarshal.Cast<byte, float>(bytes.AsSpan());
        int frameFloats = model.BoneCount * BonePose.FloatsPerMatrix;
        for (int f = 0; f < model.FrameCount; f++)
        {
            int block = f / rows, row = f - block * rows;
            model.Globals.AsSpan(f * frameFloats, frameFloats)
                .CopyTo(data.Slice((row * width + block * rowTexels) * floatsPerTexel));
        }
        return (Image.CreateFromData(width, rows, false, Image.Format.Rgbaf, bytes), rows);
    }

    public static ImageTexture BindTexture(IReadOnlyList<(int Bone, Transform3D InverseBind)> binds)
    {
        int width = Math.Max(1, binds.Count);
        int floatsPerTexel = BonePose.FloatsPerMatrix / TexelsPerBone;
        var data = new float[width * BindRows * floatsPerTexel];
        Span<float> rows = stackalloc float[BonePose.FloatsPerMatrix];
        for (int i = 0; i < binds.Count; i++)
        {
            BonePose.Write(binds[i].InverseBind, rows);
            for (int r = 0; r < TexelsPerBone; r++)
                rows.Slice(r * floatsPerTexel, floatsPerTexel).CopyTo(data.AsSpan((r * width + i) * floatsPerTexel));
            data[(TexelsPerBone * width + i) * floatsPerTexel] = binds[i].Bone;
        }
        var bytes = new byte[data.Length * sizeof(float)];
        Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
        return ImageTexture.CreateFromImage(Image.CreateFromData(width, BindRows, false, Image.Format.Rgbaf, bytes));
    }
}
