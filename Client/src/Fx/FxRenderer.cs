using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal static class FxRenderer
{
    public const double EmptyKeepSeconds = 5.0;
    public const double SweepSeconds = 1.0;

    public static readonly FxSlots Slots = new();

    private static readonly Dictionary<FxBucketKey, FxBucket> Buckets = new();
    private static readonly List<FxBucket> All = new();
    private static readonly List<FxBucket> Dirty = new();
    private static double _sweepAt;

    public static FxBucket Bucket(Rid scenario, ShaderMaterial material, Mesh mesh, Vector3 at)
    {
        var key = new FxBucketKey(scenario, material, FxCell.Of(at));
        if (Buckets.TryGetValue(key, out var bucket)) return bucket;
        bucket = new FxBucket(key, mesh);
        Buckets[key] = bucket;
        All.Add(bucket);
        return bucket;
    }

    public static int Add(FxBucket bucket, int slot, float scale, float seed)
    {
        Queue(bucket);
        return bucket.Records.Add(slot, scale, seed);
    }

    public static void Remove(FxBucket bucket, int id)
    {
        bucket.Records.Remove(id);
        Queue(bucket);
    }

    public static void Touch(FxBucket bucket, int id)
    {
        bucket.Records.Touch(id);
        Queue(bucket);
    }

    public static void Flush(double now)
    {
        if (Dirty.Count > 0)
        {
            var device = RenderingServer.GetRenderingDevice();
            foreach (var bucket in Dirty) bucket.Flush(Slots, device, now);
            Dirty.Clear();
            FxUpload.Submit();
        }
        if (now < _sweepAt) return;
        _sweepAt = now + SweepSeconds;
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var bucket = All[i];
            if (bucket.Records.Count > 0 || bucket.Dirty || now - bucket.EmptySince < EmptyKeepSeconds) continue;
            Buckets.Remove(bucket.Key);
            All.RemoveAt(i);
            bucket.Free();
        }
    }

    public static void Clear()
    {
        foreach (var bucket in All) bucket.Free();
        All.Clear();
        Buckets.Clear();
        Dirty.Clear();
    }

    private static void Queue(FxBucket bucket)
    {
        if (bucket.Dirty) return;
        bucket.Dirty = true;
        Dirty.Add(bucket);
    }
}
