using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace LibreKO.Crowd;

public sealed class CrowdRenderer : IDisposable
{
    public const int InitialEntities = 1024;
    public const float BoundsExtent = 100000f;
    public const double EmptyBucketLinger = 10.0;

    private const int ViewPlanes = 6;
    private const int FloatsPerVec4 = 4;
    private const int SurfaceMaterialDelay = 2;

    private sealed class Bucket
    {
        public Rid Multimesh;
        public required Rid Instance;
        public required int Surfaces;
        public required Transform3D Local;
        public required Mesh Mesh;
        public required Material[] Materials;
        public readonly CrowdMembers Members = new();
        public int Allocated;
        public int AllocVersion;
        public double EmptySince = double.NaN;
        public bool Removed;
        public int MaterialDelay;

        public Rid MemberBuffer;
        public int MemberBufferCapacity;
        public Rid UniformSet;
        public int BoundAllocVersion = -1;
        public int BoundEntityVersion = -1;
    }

    private readonly record struct Draw(Bucket Bucket, int Count, int AllocVersion);

    private readonly record struct Upload(Bucket Bucket, uint[] Data, int Uints);

    private sealed class Frame
    {
        public byte[] Entities = Array.Empty<byte>();
        public int EntityBytes;
        public int EntityCapacityBytes;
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
    private readonly ConcurrentQueue<Frame> _submitted = new();
    private readonly ConcurrentQueue<Frame> _spare = new();
    private readonly List<Bucket> _retiring = new();
    private readonly List<Rid> _retiringMultimeshes = new();
    private readonly Callable _renderCall;
    private float[] _entities = new float[InitialEntities * CrowdPacking.FloatsPerEntity];
    private int _nextBucket;
    private bool _shadows;
    private bool _disposed;

    private RenderingDevice? _rd;
    private Rid _shader, _pipeline, _entityBuffer, _viewBuffer;
    private int _entityBufferBytes;
    private int _entityVersion;
    private bool _gpuFailed;

    public CrowdRenderer(Rid scenario)
    {
        _scenario = scenario;
        _renderCall = Callable.From(RenderFrame);
    }

    public static bool Supported => RenderingServer.GetRenderingDevice() != null;

    public Span<float> Entities => _entities.AsSpan(0, _slots.HighWater * CrowdPacking.FloatsPerEntity);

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
            Instance = RenderingServer.InstanceCreate(), Surfaces = mesh.GetSurfaceCount(),
            Local = local, Mesh = mesh, Materials = materials,
        };
        RenderingServer.InstanceSetScenario(bucket.Instance, _scenario);
        RenderingServer.InstanceSetIgnoreCulling(bucket.Instance, true);
        if (bucket.Surfaces == 1 && materials.Length > 0)
            RenderingServer.InstanceGeometrySetMaterialOverride(bucket.Instance, materials[0].GetRid());
        Allocate(bucket, CrowdMembers.MinCapacity);
        ApplyShadows(bucket);
        int id = _nextBucket++;
        _buckets[id] = bucket;
        _drawOrder.Add(bucket);
        return id;
    }

    public void SetMember(int bucket, int slot, uint param)
    {
        if (!_buckets.TryGetValue(bucket, out var b)) return;
        b.Members.Set(slot, param);
        b.EmptySince = double.NaN;
        if (b.Members.Count > b.Allocated) Allocate(b, b.Members.Capacity);
    }

    public void RemoveMember(int bucket, int slot)
    {
        if (_buckets.TryGetValue(bucket, out var b)) b.Members.Remove(slot);
    }

    public void SetShadows(bool on)
    {
        if (_shadows == on) return;
        _shadows = on;
        foreach (var b in _buckets.Values) ApplyShadows(b);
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

    public bool Failed => _gpuFailed;

    public void Submit(Transform3D camera, IReadOnlyList<Plane> frustum, float maxDistance)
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
        int bytes = _slots.HighWater * CrowdPacking.FloatsPerEntity * sizeof(float);
        if (frame.Entities.Length < bytes) frame.Entities = new byte[Math.Max(bytes, _entities.Length * sizeof(float))];
        MemoryMarshal.AsBytes(_entities.AsSpan(0, _slots.HighWater * CrowdPacking.FloatsPerEntity))
            .CopyTo(frame.Entities);
        frame.EntityBytes = bytes;
        frame.EntityCapacityBytes = _entities.Length * sizeof(float);

        var view = MemoryMarshal.Cast<byte, float>(frame.View.AsSpan());
        for (int k = 0; k < ViewPlanes && k < frustum.Count; k++)
        {
            var p = frustum[k];
            view[k * FloatsPerVec4] = p.Normal.X;
            view[k * FloatsPerVec4 + 1] = p.Normal.Y;
            view[k * FloatsPerVec4 + 2] = p.Normal.Z;
            view[k * FloatsPerVec4 + 3] = p.D;
        }
        int eye = ViewPlanes * FloatsPerVec4;
        view[eye] = camera.Origin.X;
        view[eye + 1] = camera.Origin.Y;
        view[eye + 2] = camera.Origin.Z;
        view[eye + 3] = maxDistance;

        foreach (var b in _drawOrder)
        {
            if (b.MaterialDelay > 0 && --b.MaterialDelay == 0)
            {
                for (int s = 0; s < b.Surfaces && s < b.Materials.Length; s++)
                    RenderingServer.InstanceSetSurfaceOverrideMaterial(b.Instance, s, b.Materials[s].GetRid());
                RenderingServer.InstanceSetVisible(b.Instance, true);
            }
            if (b.Members.Dirty)
            {
                var packed = b.Members.Packed;
                var copy = ArrayPool<uint>.Shared.Rent(Math.Max(packed.Length, CrowdPacking.UintsPerMember));
                packed.CopyTo(copy);
                frame.Uploads.Add(new Upload(b, copy, packed.Length));
                b.Members.Dirty = false;
            }
            frame.Draws.Add(new Draw(b, b.Members.Count, b.AllocVersion));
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

    private void RemoveBucket(int id)
    {
        if (!_buckets.Remove(id, out var b)) return;
        b.Removed = true;
        _drawOrder.Remove(b);
        RenderingServer.FreeRid(b.Instance);
        _retiringMultimeshes.Add(b.Multimesh);
        _retiring.Add(b);
    }

    private void Allocate(Bucket b, int capacity)
    {
        int size = CrowdMembers.MinCapacity;
        while (size < capacity) size *= 2;
        var multimesh = RenderingServer.MultimeshCreate();
        RenderingServer.MultimeshAllocateData(multimesh, size, RenderingServer.MultimeshTransformFormat.Transform3D,
                                              colorFormat: true, customDataFormat: true, useIndirect: true);
        RenderingServer.MultimeshSetMesh(multimesh, b.Mesh.GetRid());
        RenderingServer.MultimeshSetCustomAabb(multimesh,
            new Aabb(-Vector3.One * BoundsExtent, Vector3.One * (2f * BoundsExtent)));
        RenderingServer.InstanceSetBase(b.Instance, multimesh);
        if (b.Multimesh.IsValid) _retiringMultimeshes.Add(b.Multimesh);
        b.Multimesh = multimesh;
        b.Allocated = size;
        b.AllocVersion++;
        if (b.Surfaces <= 1) return;
        b.MaterialDelay = SurfaceMaterialDelay;
        RenderingServer.InstanceSetVisible(b.Instance, false);
    }

    private void ApplyShadows(Bucket b) =>
        RenderingServer.InstanceGeometrySetCastShadowsSetting(b.Instance,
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

    private void RenderFinal()
    {
        RenderFrame();
        if (_rd == null) return;
        FreeGpu(_entityBuffer);
        FreeGpu(_viewBuffer);
        FreeGpu(_pipeline);
        FreeGpu(_shader);
    }

    private void RenderFrame()
    {
        if (!_submitted.TryDequeue(out var frame)) return;
        try
        {
            if (!_gpuFailed && EnsureGpu()) Process(frame);
            foreach (var b in frame.Retired)
            {
                FreeGpu(b.MemberBuffer);
                b.MemberBuffer = default;
                b.UniformSet = default;
            }
            foreach (var multimesh in frame.RetiredMultimeshes)
            {
                FreeGpu(RenderingServer.MultimeshGetCommandBufferRdRid(multimesh));
                RenderingServer.FreeRid(multimesh);
            }
        }
        finally
        {
            foreach (var u in frame.Uploads) ArrayPool<uint>.Shared.Return(u.Data);
            _spare.Enqueue(frame);
        }
    }

    private bool EnsureGpu()
    {
        if (_rd != null) return true;
        _rd = RenderingServer.GetRenderingDevice();
        if (_rd == null) { _gpuFailed = true; return false; }
        var source = new RDShaderSource { Language = RenderingDevice.ShaderLanguage.Glsl, SourceCompute = CrowdCull.Source() };
        var spirv = _rd.ShaderCompileSpirVFromSource(source);
        if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
        {
            GD.PushError($"[crowd] cull shader: {spirv.CompileErrorCompute}");
            _gpuFailed = true;
            return false;
        }
        _shader = _rd.ShaderCreateFromSpirV(spirv, "crowd_cull");
        _pipeline = _rd.ComputePipelineCreate(_shader);
        _viewBuffer = _rd.StorageBufferCreate(CrowdCull.ViewBytes);
        return true;
    }

    private void Process(Frame frame)
    {
        var rd = _rd!;
        if (_entityBufferBytes < frame.EntityCapacityBytes)
        {
            FreeGpu(_entityBuffer);
            _entityBufferBytes = frame.EntityCapacityBytes;
            _entityBuffer = rd.StorageBufferCreate((uint)_entityBufferBytes);
            _entityVersion++;
        }
        if (frame.EntityBytes > 0)
            rd.BufferUpdate(_entityBuffer, 0, (uint)frame.EntityBytes, frame.Entities.AsSpan(0, frame.EntityBytes));
        rd.BufferUpdate(_viewBuffer, 0, CrowdCull.ViewBytes, frame.View);

        foreach (var u in frame.Uploads)
        {
            var b = u.Bucket;
            if (b.Removed) continue;
            int bytes = Math.Max(u.Uints, CrowdPacking.UintsPerMember) * sizeof(uint);
            if (b.MemberBufferCapacity < bytes)
            {
                FreeGpu(b.MemberBuffer);
                int capacity = Math.Max(bytes, CrowdMembers.MinCapacity * CrowdPacking.UintsPerMember * sizeof(uint));
                while (capacity < bytes) capacity *= 2;
                b.MemberBuffer = rd.StorageBufferCreate((uint)capacity);
                b.MemberBufferCapacity = capacity;
                b.BoundAllocVersion = -1;
            }
            if (u.Uints > 0)
                rd.BufferUpdate(b.MemberBuffer, 0, (uint)(u.Uints * sizeof(uint)),
                                MemoryMarshal.AsBytes(u.Data.AsSpan(0, u.Uints)));
        }

        Span<byte> push = stackalloc byte[CrowdCull.PushConstantBytes];
        var pushFloats = MemoryMarshal.Cast<byte, float>(push);
        var pushUints = MemoryMarshal.Cast<byte, uint>(push);
        long list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, _pipeline);
        foreach (var d in frame.Draws)
        {
            var b = d.Bucket;
            if (b.Removed || !b.MemberBuffer.IsValid) continue;
            if (b.BoundAllocVersion != d.AllocVersion || b.BoundEntityVersion != _entityVersion
                || !rd.UniformSetIsValid(b.UniformSet))
            {
                b.UniformSet = BindBucket(rd, b);
                b.BoundAllocVersion = d.AllocVersion;
                b.BoundEntityVersion = _entityVersion;
            }
            if (!b.UniformSet.IsValid) continue;
            BonePose.Write(b.Local, pushFloats);
            pushUints[BonePose.FloatsPerMatrix] = (uint)d.Count;
            pushUints[BonePose.FloatsPerMatrix + 1] = (uint)b.Surfaces;
            pushUints[BonePose.FloatsPerMatrix + 2] = 0;
            pushUints[BonePose.FloatsPerMatrix + 3] = 0;
            rd.ComputeListBindUniformSet(list, b.UniformSet, 0);
            rd.ComputeListSetPushConstant(list, push, (uint)push.Length);
            rd.ComputeListDispatch(list, 1, 1, 1);
        }
        rd.ComputeListEnd();
    }

    private Rid BindBucket(RenderingDevice rd, Bucket b)
    {
        var instances = RenderingServer.MultimeshGetBufferRdRid(b.Multimesh);
        var commands = RenderingServer.MultimeshGetCommandBufferRdRid(b.Multimesh);
        if (!instances.IsValid || !commands.IsValid) return default;
        var uniforms = new Godot.Collections.Array<RDUniform>
        {
            Storage(0, _entityBuffer),
            Storage(1, _viewBuffer),
            Storage(2, b.MemberBuffer),
            Storage(3, instances),
            Storage(4, commands),
        };
        return rd.UniformSetCreate(uniforms, _shader, 0);
    }

    private static RDUniform Storage(int binding, Rid buffer)
    {
        var u = new RDUniform { UniformType = RenderingDevice.UniformType.StorageBuffer, Binding = binding };
        u.AddId(buffer);
        return u;
    }

    private void FreeGpu(Rid rid)
    {
        if (_rd != null && rid.IsValid) _rd.FreeRid(rid);
    }
}
