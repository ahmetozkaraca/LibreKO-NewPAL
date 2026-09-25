using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal sealed class FxBucket
{
    private const int InitialCapacity = 64;
    private const int ShrinkRatio = 4;
    private const int Headroom = 2;

    public readonly FxBucketRecords Records = new();
    public readonly ShaderMaterial Material;
    public readonly Rid Scenario;
    public readonly bool BackToFront;
    public bool Dirty;
    private readonly Rid _multimesh;
    private readonly Rid _instance;
    private float[] _buffer = System.Array.Empty<float>();
    private bool _shown;

    public FxBucket(Rid scenario, ShaderMaterial material, Mesh mesh, bool backToFront)
    {
        Scenario = scenario;
        Material = material;
        BackToFront = backToFront;
        _multimesh = RenderingServer.MultimeshCreate();
        RenderingServer.MultimeshSetMesh(_multimesh, mesh.GetRid());
        _instance = RenderingServer.InstanceCreate2(_multimesh, scenario);
        RenderingServer.InstanceGeometrySetMaterialOverride(_instance, material.GetRid());
        RenderingServer.InstanceGeometrySetCastShadowsSetting(_instance, RenderingServer.ShadowCastingSetting.Off);
        RenderingServer.InstanceSetVisible(_instance, false);
        Allocate(InitialCapacity);
    }

    public void Flush(FxSlots slots, Vector3 eye)
    {
        Dirty = false;
        int capacity = _buffer.Length / FxBucketRecords.Stride;
        if (Records.Count > capacity || (capacity > InitialCapacity && Records.Count * ShrinkRatio < capacity))
            Allocate(Mathf.Max(InitialCapacity, Mathf.NearestPo2(Records.Count * Headroom)));
        int count = Records.Pack(slots, _buffer, eye, BackToFront, out var bounds);
        if (count == 0)
        {
            Show(false);
            return;
        }
        RenderingServer.MultimeshSetBuffer(_multimesh, _buffer);
        RenderingServer.MultimeshSetVisibleInstances(_multimesh, count);
        RenderingServer.MultimeshSetCustomAabb(_multimesh, bounds);
        Show(true);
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

    private void Allocate(int capacity)
    {
        _buffer = new float[capacity * FxBucketRecords.Stride];
        RenderingServer.MultimeshAllocateData(_multimesh, capacity, RenderingServer.MultimeshTransformFormat.Transform3D,
            colorFormat: true, customDataFormat: true);
    }
}

internal static class FxRenderer
{
    public static readonly FxSlots Slots = new();

    private static readonly Dictionary<(Rid Scenario, ShaderMaterial Material), FxBucket> Buckets = new();
    private static readonly List<FxBucket> All = new();
    private static readonly List<FxBucket> Dirty = new();

    public static FxBucket Bucket(Rid scenario, ShaderMaterial material, Mesh mesh, bool backToFront)
    {
        if (Buckets.TryGetValue((scenario, material), out var bucket)) return bucket;
        bucket = new FxBucket(scenario, material, mesh, backToFront);
        Buckets[(scenario, material)] = bucket;
        All.Add(bucket);
        return bucket;
    }

    public static int Add(FxBucket bucket, int slot, float scale, float seed, float density)
    {
        Touch(bucket);
        return bucket.Records.Add(slot, scale, seed, density);
    }

    public static void Remove(FxBucket bucket, int id)
    {
        bucket.Records.Remove(id);
        Touch(bucket);
    }

    public static void Touch(FxBucket bucket)
    {
        if (bucket.Dirty) return;
        bucket.Dirty = true;
        Dirty.Add(bucket);
    }

    public static void Flush(Vector3 eye, Rid keepScenario)
    {
        foreach (var bucket in Dirty)
        {
            bucket.Flush(Slots, eye);
            if (bucket.Records.Count == 0 && bucket.Scenario != keepScenario) Drop(bucket);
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

    private static void Drop(FxBucket bucket)
    {
        Buckets.Remove((bucket.Scenario, bucket.Material));
        All.Remove(bucket);
        bucket.Free();
    }
}
