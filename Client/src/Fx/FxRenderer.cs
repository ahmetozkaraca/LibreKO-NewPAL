using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal sealed class FxBucket
{
    public readonly FxBucketRecords Records = new();
    public readonly ShaderMaterial Material;
    public readonly Rid Scenario;
    public bool Dirty;
    private readonly Rid _multimesh;
    private readonly Rid _instance;
    private Rid _buffer;
    private int _allocated;
    private int _visible = -1;
    private bool _shown;

    public FxBucket(Rid scenario, ShaderMaterial material, Mesh mesh)
    {
        Scenario = scenario;
        Material = material;
        _multimesh = RenderingServer.MultimeshCreate();
        RenderingServer.MultimeshSetMesh(_multimesh, mesh.GetRid());
        _instance = RenderingServer.InstanceCreate2(_multimesh, scenario);
        RenderingServer.InstanceGeometrySetMaterialOverride(_instance, material.GetRid());
        RenderingServer.InstanceGeometrySetCastShadowsSetting(_instance, RenderingServer.ShadowCastingSetting.Off);
        RenderingServer.InstanceSetVisible(_instance, false);
    }

    public void Flush(FxSlots slots, RenderingDevice? device)
    {
        Dirty = false;
        if (_allocated != Records.Capacity)
        {
            _allocated = Records.Capacity;
            RenderingServer.MultimeshAllocateData(_multimesh, _allocated, RenderingServer.MultimeshTransformFormat.Transform3D,
                colorFormat: true, customDataFormat: true);
            _buffer = RenderingServer.MultimeshGetBufferRdRid(_multimesh);
            _visible = -1;
        }
        bool full = Records.Reallocated;
        Records.Write(slots);
        if (device == null || !_buffer.IsValid) RenderingServer.MultimeshSetBuffer(_multimesh, Records.Data);
        else if (full) FxUpload.Range(device, _buffer, Records.Data, 0, Records.Count);
        else FxUpload.Range(device, _buffer, Records.Data, Records.DirtyFrom, Records.DirtyTo);
        Records.Uploaded();
        if (_visible != Records.Count)
        {
            _visible = Records.Count;
            RenderingServer.MultimeshSetVisibleInstances(_multimesh, _visible);
        }
        if (Records.BoundsChanged) RenderingServer.MultimeshSetCustomAabb(_multimesh, Records.Bounds);
        Show(Records.Count > 0);
    }

    public void Free()
    {
        RenderingServer.FreeRid(_instance);
        RenderingServer.FreeRid(_multimesh);
    }

    private void Show(bool shown)
    {
        if (_shown == shown) return;
        _shown = shown;
        RenderingServer.InstanceSetVisible(_instance, shown);
    }
}

internal static class FxUpload
{
    private const int FloatBytes = sizeof(float);
    private static readonly Dictionary<int, byte[]> Scratch = new();

    public static void Range(RenderingDevice device, Rid buffer, float[] data, int from, int to)
    {
        if (to <= from) return;
        int offset = from * FxBucketRecords.Stride * FloatBytes;
        int size = (to - from) * FxBucketRecords.Stride * FloatBytes;
        int pooled = Mathf.NearestPo2(size);
        if (!Scratch.TryGetValue(pooled, out var bytes)) Scratch[pooled] = bytes = new byte[pooled];
        System.Buffer.BlockCopy(data, offset, bytes, 0, size);
        device.BufferUpdate(buffer, (uint)offset, (uint)size, bytes);
    }
}

internal static class FxRenderer
{
    public static readonly FxSlots Slots = new();

    private static readonly Dictionary<(Rid Scenario, ShaderMaterial Material), FxBucket> Buckets = new();
    private static readonly List<FxBucket> All = new();
    private static readonly List<FxBucket> Dirty = new();

    public static FxBucket Bucket(Rid scenario, ShaderMaterial material, Mesh mesh)
    {
        if (Buckets.TryGetValue((scenario, material), out var bucket)) return bucket;
        bucket = new FxBucket(scenario, material, mesh);
        Buckets[(scenario, material)] = bucket;
        All.Add(bucket);
        return bucket;
    }

    public static int Add(FxBucket bucket, int slot, float scale, float seed, float density)
    {
        Queue(bucket);
        return bucket.Records.Add(slot, scale, seed, density);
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

    public static void Flush(Rid keepScenario)
    {
        if (Dirty.Count == 0) return;
        var device = RenderingServer.GetRenderingDevice();
        foreach (var bucket in Dirty)
        {
            if (bucket.Records.Count == 0 && bucket.Scenario != keepScenario)
            {
                Drop(bucket);
                continue;
            }
            bucket.Flush(Slots, device);
        }
        Dirty.Clear();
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

    private static void Drop(FxBucket bucket)
    {
        Buckets.Remove((bucket.Scenario, bucket.Material));
        All.Remove(bucket);
        bucket.Free();
    }
}
