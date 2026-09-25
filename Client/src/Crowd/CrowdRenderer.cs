using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace LibreKO.Crowd;

public sealed partial class CrowdRenderer : IDisposable
{
    public const int InitialEntities = 1024;
    public const double EmptyBucketLinger = 10.0;

    private const int SurfaceMaterialDelay = 2;
    private const int FitInterval = 64;

    private sealed class Target
    {
        public required Rid Instance;
        public required Rid Multimesh;
        public required int Allocated;
        public required int Version;
        public int Delay;
    }

    private sealed class Bucket
    {
        public required int Surfaces;
        public required Transform3D Local;
        public required Mesh Mesh;
        public required Material[] Materials;
        public required int Counter;
        public readonly CrowdMembers Members = new();
        public Target? Current;
        public Target? Pending;
        public Aabb Bounds;
        public CrowdBounds Fit;
        public bool Grown;
        public bool Shown;
        public bool FitDue = true;
        public double EmptySince = double.NaN;
        public bool Removed;

        public Rid MemberBuffer;
        public int MemberBufferCapacity;
        public Rid UniformSet;
        public int BoundVersion = -1;
        public int BoundGpuVersion = -1;

        public int Capacity => Pending?.Allocated ?? Current?.Allocated ?? 0;
    }

    private readonly record struct Draw(Bucket Bucket, int Count, Rid Multimesh, int Capacity, int Version);

    private readonly record struct Upload(Bucket Bucket, uint[] Data, int Uints);

    private sealed class Frame
    {
        public byte[] Entities = Array.Empty<byte>();
        public int EntityBytes;
        public int EntityCount;
        public int EntityCapacity;
        public int Counters;
        public readonly byte[] View = new byte[CrowdCull.ViewBytes];
        public readonly List<Upload> Uploads = new();
        public readonly List<Draw> Draws = new();
        public readonly List<Bucket> Retired = new();
        public readonly List<Rid> RetiredMultimeshes = new();
    }

    private readonly Rid _scenario;
    private readonly Dictionary<int, Bucket> _buckets = new();
    private readonly List<Bucket> _drawOrder = new();
    private readonly List<int> _expired = new();
    private readonly SlotPool _slots = new();
    private readonly SlotPool _counters = new();
    private readonly CrowdAnchors _anchors = new();
    private readonly List<CrowdGrow> _grows = new();
    private readonly ConcurrentQueue<Frame> _submitted = new();
    private readonly ConcurrentQueue<Frame> _spare = new();
    private readonly List<Bucket> _retiring = new();
    private readonly List<Rid> _retiringMultimeshes = new();
    private readonly Callable _renderCall;
    private float[] _entities = new float[InitialEntities * CrowdPacking.FloatsPerEntity];
    private int _nextBucket;
    private int _nextVersion;
    private int _frameCount;
    private bool _shadows;
    private bool _disposed;

    public CrowdRenderer(Rid scenario)
    {
        _scenario = scenario;
        _renderCall = Callable.From(RenderFrame);
    }

    public static bool Supported => RenderingServer.GetRenderingDevice() != null;

    public Span<float> Entities => _entities.AsSpan(0, _slots.HighWater * CrowdPacking.FloatsPerEntity);

    public bool Failed => _gpuFailed;

    public int TakeSlot()
    {
        int slot = _slots.Take();
        int need = (slot + 1) * CrowdPacking.FloatsPerEntity;
        if (need > _entities.Length) Array.Resize(ref _entities, Math.Max(need, _entities.Length * 2));
        CrowdPacking.Hide(_entities, slot);
        return slot;
    }

    public void ReleaseSlot(int slot)
    {
        CrowdPacking.Hide(_entities, slot);
        _slots.Release(slot);
    }

    public int AddBucket(Mesh mesh, Material[] materials, Transform3D local)
    {
        var bucket = new Bucket
        {
            Surfaces = mesh.GetSurfaceCount(), Local = local, Mesh = mesh, Materials = materials,
            Counter = _counters.Take(),
        };
        Allocate(bucket, CrowdMembers.MinCapacity);
        int id = _nextBucket++;
        _buckets[id] = bucket;
        _drawOrder.Add(bucket);
        return id;
    }

    public void SetMember(int bucket, int slot, uint param)
    {
        if (!_buckets.TryGetValue(bucket, out var b)) return;
        int before = b.Members.Count;
        b.Members.Set(slot, param);
        if (b.Members.Count > before) _anchors.Join(slot, bucket);
        b.EmptySince = double.NaN;
        if (b.Members.Count > b.Capacity) Allocate(b, b.Members.Capacity);
    }

    public void RemoveMember(int bucket, int slot)
    {
        if (!_buckets.TryGetValue(bucket, out var b) || !b.Members.Remove(slot)) return;
        _anchors.Leave(slot, bucket);
        b.FitDue = true;
    }

    public void SetShadows(bool on)
    {
        if (_shadows == on) return;
        _shadows = on;
        foreach (var b in _drawOrder)
        {
            if (b.Current != null) ApplyShadows(b.Current.Instance);
            if (b.Pending != null) ApplyShadows(b.Pending.Instance);
        }
    }

    public void TakeExpiredBuckets(double now, List<int> into)
    {
        _expired.Clear();
        foreach (var (id, b) in _buckets)
        {
            if (b.Members.Count > 0) continue;
            if (double.IsNaN(b.EmptySince)) b.EmptySince = now;
            else if (now - b.EmptySince >= EmptyBucketLinger) _expired.Add(id);
        }
        foreach (int id in _expired)
        {
            RemoveBucket(id);
            into.Add(id);
        }
    }

    public void Submit(Vector3 eye, ReadOnlySpan<Plane> frustum, float maxDistance)
    {
        if (_disposed) return;
        if (_gpuFailed)
        {
            foreach (var multimesh in _retiringMultimeshes) RenderingServer.FreeRid(multimesh);
            _retiringMultimeshes.Clear();
            _retiring.Clear();
            return;
        }
        var frame = TakeFrame();
        int floats = _slots.HighWater * CrowdPacking.FloatsPerEntity;
        int bytes = floats * sizeof(float);
        if (frame.Entities.Length < bytes) frame.Entities = new byte[Math.Max(bytes, _entities.Length * sizeof(float))];
        MemoryMarshal.AsBytes(_entities.AsSpan(0, floats)).CopyTo(frame.Entities);
        frame.EntityBytes = bytes;
        frame.EntityCount = _slots.HighWater;
        frame.EntityCapacity = _entities.Length / CrowdPacking.FloatsPerEntity;
        frame.Counters = _counters.HighWater;
        WriteView(frame.View, eye, frustum, maxDistance);

        GrowBuckets();
        _frameCount++;
        for (int i = 0; i < _drawOrder.Count; i++)
        {
            var b = _drawOrder[i];
            AdvancePending(b);
            if (b.FitDue || CrowdBounds.RefitDue(i, _frameCount, FitInterval)) FitBounds(b);
            else if (b.Grown) ApplyBounds(b);
            if (b.Members.Dirty)
            {
                var packed = b.Members.Packed;
                var copy = ArrayPool<uint>.Shared.Rent(Math.Max(packed.Length, CrowdPacking.UintsPerMember));
                packed.CopyTo(copy);
                frame.Uploads.Add(new Upload(b, copy, packed.Length));
                b.Members.Dirty = false;
            }
            if (b.Shown && b.Current is { } target)
                frame.Draws.Add(new Draw(b, b.Members.Count, target.Multimesh, target.Allocated, target.Version));
        }
        TakeRetired(frame);
        _submitted.Enqueue(frame);
        RenderingServer.CallOnRenderThread(_renderCall);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var id in new List<int>(_buckets.Keys)) RemoveBucket(id);
        var frame = TakeFrame();
        TakeRetired(frame);
        _submitted.Enqueue(frame);
        RenderingServer.CallOnRenderThread(Callable.From(RenderFinal));
    }

    private static void WriteView(byte[] into, Vector3 eye, ReadOnlySpan<Plane> frustum, float maxDistance)
    {
        var view = MemoryMarshal.Cast<byte, float>(into.AsSpan());
        for (int k = 0; k < CrowdCull.ViewPlanes && k < frustum.Length; k++)
        {
            var p = frustum[k];
            int at = k * CrowdPacking.FloatsPerVec4;
            view[at] = p.Normal.X;
            view[at + 1] = p.Normal.Y;
            view[at + 2] = p.Normal.Z;
            view[at + 3] = p.D;
        }
        int eyeAt = CrowdCull.ViewPlanes * CrowdPacking.FloatsPerVec4;
        view[eyeAt] = eye.X;
        view[eyeAt + 1] = eye.Y;
        view[eyeAt + 2] = eye.Z;
        view[eyeAt + 3] = maxDistance;
    }

    private void GrowBuckets()
    {
        _grows.Clear();
        _anchors.Sweep(_entities, _slots.HighWater, _grows);
        foreach (var grow in _grows)
        {
            if (!_buckets.TryGetValue(grow.Bucket, out var b)) continue;
            b.Fit.Add(grow.Center, grow.Reach);
            b.Grown = true;
        }
    }

    private void FitBounds(Bucket b)
    {
        b.FitDue = false;
        b.Fit = new CrowdBounds();
        _anchors.Fit(b.Members, ref b.Fit);
        ApplyBounds(b);
    }

    private static void ApplyBounds(Bucket b)
    {
        b.Grown = false;
        bool shown = !b.Fit.Empty && b.Current != null;
        if (shown && CrowdBounds.NeedsUpdate(b.Bounds, b.Fit.Tight))
        {
            b.Bounds = b.Fit.Padded;
            RenderingServer.MultimeshSetCustomAabb(b.Current!.Multimesh, b.Bounds);
        }
        SetShown(b, shown);
    }

    private static void SetShown(Bucket b, bool shown)
    {
        if (b.Shown == shown) return;
        b.Shown = shown;
        if (b.Current != null) RenderingServer.InstanceSetVisible(b.Current.Instance, shown);
    }

    private void AdvancePending(Bucket b)
    {
        if (b.Pending is not { } pending || --pending.Delay > 0) return;
        for (int s = 0; s < b.Surfaces && s < b.Materials.Length; s++)
            RenderingServer.InstanceSetSurfaceOverrideMaterial(pending.Instance, s, b.Materials[s].GetRid());
        if (b.Current != null) DropTarget(b.Current);
        b.Current = pending;
        b.Pending = null;
        b.Bounds = default;
        b.Shown = false;
        b.FitDue = true;
    }

    private void RemoveBucket(int id)
    {
        if (!_buckets.Remove(id, out var b)) return;
        b.Removed = true;
        _drawOrder.Remove(b);
        if (b.Current != null) DropTarget(b.Current);
        if (b.Pending != null) DropTarget(b.Pending);
        b.Current = null;
        b.Pending = null;
        _counters.Release(b.Counter);
        _retiring.Add(b);
    }

    private void DropTarget(Target target)
    {
        RenderingServer.FreeRid(target.Instance);
        _retiringMultimeshes.Add(target.Multimesh);
    }

    private void Allocate(Bucket b, int capacity)
    {
        int size = CrowdMembers.MinCapacity;
        while (size < capacity) size *= 2;
        if (b.Surfaces > 1)
        {
            if (b.Pending != null)
            {
                if (b.Pending.Allocated >= size) return;
                DropTarget(b.Pending);
            }
            b.Pending = NewTarget(b, size);
            b.Pending.Delay = SurfaceMaterialDelay;
            return;
        }
        if (b.Current == null)
        {
            b.Current = NewTarget(b, size);
            return;
        }
        var multimesh = NewMultimesh(b, size);
        RenderingServer.InstanceSetBase(b.Current.Instance, multimesh);
        _retiringMultimeshes.Add(b.Current.Multimesh);
        b.Current.Multimesh = multimesh;
        b.Current.Allocated = size;
        b.Current.Version = _nextVersion++;
        b.Bounds = default;
        b.FitDue = true;
    }

    private Target NewTarget(Bucket b, int size)
    {
        var instance = RenderingServer.InstanceCreate();
        RenderingServer.InstanceSetScenario(instance, _scenario);
        RenderingServer.InstanceSetVisible(instance, false);
        ApplyShadows(instance);
        if (b.Surfaces == 1 && b.Materials.Length > 0)
            RenderingServer.InstanceGeometrySetMaterialOverride(instance, b.Materials[0].GetRid());
        var multimesh = NewMultimesh(b, size);
        RenderingServer.InstanceSetBase(instance, multimesh);
        return new Target { Instance = instance, Multimesh = multimesh, Allocated = size, Version = _nextVersion++ };
    }

    private static Rid NewMultimesh(Bucket b, int size)
    {
        var multimesh = RenderingServer.MultimeshCreate();
        RenderingServer.MultimeshAllocateData(multimesh, size, RenderingServer.MultimeshTransformFormat.Transform3D,
                                              colorFormat: true, customDataFormat: true, useIndirect: true);
        RenderingServer.MultimeshSetMesh(multimesh, b.Mesh.GetRid());
        return multimesh;
    }

    private void ApplyShadows(Rid instance) =>
        RenderingServer.InstanceGeometrySetCastShadowsSetting(instance,
            _shadows ? RenderingServer.ShadowCastingSetting.On : RenderingServer.ShadowCastingSetting.Off);

    private Frame TakeFrame()
    {
        if (!_spare.TryDequeue(out var frame)) frame = new Frame();
        frame.Uploads.Clear();
        frame.Draws.Clear();
        frame.Retired.Clear();
        frame.RetiredMultimeshes.Clear();
        return frame;
    }

    private void TakeRetired(Frame frame)
    {
        frame.Retired.AddRange(_retiring);
        _retiring.Clear();
        frame.RetiredMultimeshes.AddRange(_retiringMultimeshes);
        _retiringMultimeshes.Clear();
    }
}
