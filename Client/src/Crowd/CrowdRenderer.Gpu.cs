using System;
using System.Buffers;
using System.Runtime.InteropServices;
using Godot;

namespace LibreKO.Crowd;

public sealed partial class CrowdRenderer
{
    private RenderingDevice? _rd;
    private Rid _placeShader, _placePipeline, _gatherShader, _gatherPipeline;
    private Rid _entityBuffer, _viewBuffer, _placedBuffer, _counterBuffer, _placeSet;
    private int _entityCapacity;
    private int _counterCapacity;
    private int _gpuVersion;
    private int _placeSetVersion = -1;
    private bool _gpuFailed;

    private void RenderFinal()
    {
        RenderFrame();
        if (_rd == null) return;
        FreeGpu(_entityBuffer);
        FreeGpu(_viewBuffer);
        FreeGpu(_placedBuffer);
        FreeGpu(_counterBuffer);
        FreeGpu(_placePipeline);
        FreeGpu(_placeShader);
        FreeGpu(_gatherPipeline);
        FreeGpu(_gatherShader);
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
        if (_rd == null || !Compile(_rd, CrowdCull.PlaceSource(), "crowd_place", out _placeShader, out _placePipeline)
            || !Compile(_rd, CrowdCull.GatherSource(), "crowd_gather", out _gatherShader, out _gatherPipeline))
        {
            _gpuFailed = true;
            return false;
        }
        _viewBuffer = _rd.StorageBufferCreate(CrowdCull.ViewBytes);
        return true;
    }

    private static bool Compile(RenderingDevice rd, string source, string name, out Rid shader, out Rid pipeline)
    {
        shader = pipeline = default;
        var spirv = rd.ShaderCompileSpirVFromSource(new RDShaderSource
        {
            Language = RenderingDevice.ShaderLanguage.Glsl, SourceCompute = source,
        });
        if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
        {
            GD.PushError($"[crowd] {name} shader: {spirv.CompileErrorCompute}");
            return false;
        }
        shader = rd.ShaderCreateFromSpirV(spirv, name);
        pipeline = rd.ComputePipelineCreate(shader);
        return true;
    }

    private void Process(Frame frame)
    {
        var rd = _rd!;
        if (_entityCapacity < frame.EntityCapacity)
        {
            FreeGpu(_entityBuffer);
            FreeGpu(_placedBuffer);
            _entityCapacity = frame.EntityCapacity;
            _entityBuffer = rd.StorageBufferCreate((uint)(_entityCapacity * CrowdPacking.FloatsPerEntity * sizeof(float)));
            _placedBuffer = rd.StorageBufferCreate((uint)(_entityCapacity * CrowdCull.PlacedBytes));
            _gpuVersion++;
        }
        if (_counterCapacity < frame.Counters)
        {
            FreeGpu(_counterBuffer);
            _counterCapacity = Math.Max(frame.Counters, _counterCapacity * 2);
            _counterBuffer = rd.StorageBufferCreate((uint)(_counterCapacity * CrowdCull.CounterBytes));
            _gpuVersion++;
        }
        UploadMembers(rd, frame);
        if (frame.EntityCount == 0 || frame.Draws.Count == 0) return;
        rd.BufferUpdate(_entityBuffer, 0, (uint)frame.EntityBytes, frame.Entities.AsSpan(0, frame.EntityBytes));
        rd.BufferUpdate(_viewBuffer, 0, CrowdCull.ViewBytes, frame.View);
        rd.BufferClear(_counterBuffer, 0, (uint)(frame.Counters * CrowdCull.CounterBytes));
        Place(rd, frame.EntityCount);
        Gather(rd, frame);
    }

    private void UploadMembers(RenderingDevice rd, Frame frame)
    {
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
                b.BoundVersion = -1;
            }
            if (u.Uints > 0)
                rd.BufferUpdate(b.MemberBuffer, 0, (uint)(u.Uints * sizeof(uint)),
                                MemoryMarshal.AsBytes(u.Data.AsSpan(0, u.Uints)));
        }
    }

    private void Place(RenderingDevice rd, int entities)
    {
        if (_placeSetVersion != _gpuVersion)
        {
            _placeSet = rd.UniformSetCreate(new Godot.Collections.Array<RDUniform>
            {
                Storage(0, _entityBuffer), Storage(1, _viewBuffer), Storage(2, _placedBuffer),
            }, _placeShader, 0);
            _placeSetVersion = _gpuVersion;
        }
        Span<byte> push = stackalloc byte[CrowdCull.PlacePushBytes];
        push.Clear();
        MemoryMarshal.Cast<byte, uint>(push)[0] = (uint)entities;
        long list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, _placePipeline);
        rd.ComputeListBindUniformSet(list, _placeSet, 0);
        rd.ComputeListSetPushConstant(list, push, (uint)push.Length);
        rd.ComputeListDispatch(list, (uint)CrowdCull.Groups(entities), 1, 1);
        rd.ComputeListEnd();
    }

    private void Gather(RenderingDevice rd, Frame frame)
    {
        Span<byte> push = stackalloc byte[CrowdCull.GatherPushBytes];
        var pushFloats = MemoryMarshal.Cast<byte, float>(push);
        var pushUints = MemoryMarshal.Cast<byte, uint>(push);
        const int countAt = BonePose.FloatsPerMatrix;
        long list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, _gatherPipeline);
        foreach (var d in frame.Draws)
        {
            var b = d.Bucket;
            if (b.Removed || !b.MemberBuffer.IsValid) continue;
            if (b.BoundVersion != d.Version || b.BoundGpuVersion != _gpuVersion)
            {
                b.UniformSet = BindBucket(rd, b, d.Multimesh);
                b.BoundVersion = d.Version;
                b.BoundGpuVersion = _gpuVersion;
            }
            if (!b.UniformSet.IsValid) continue;
            BonePose.Write(b.Local, pushFloats);
            pushUints[countAt] = (uint)d.Count;
            pushUints[countAt + 1] = (uint)b.Surfaces;
            pushUints[countAt + 2] = (uint)b.Counter;
            pushUints[countAt + 3] = (uint)d.Capacity;
            rd.ComputeListBindUniformSet(list, b.UniformSet, 0);
            rd.ComputeListSetPushConstant(list, push, (uint)push.Length);
            rd.ComputeListDispatch(list, (uint)CrowdCull.Groups(d.Count), 1, 1);
        }
        rd.ComputeListEnd();
    }

    private Rid BindBucket(RenderingDevice rd, Bucket b, Rid multimesh)
    {
        var instances = RenderingServer.MultimeshGetBufferRdRid(multimesh);
        var commands = RenderingServer.MultimeshGetCommandBufferRdRid(multimesh);
        if (!instances.IsValid || !commands.IsValid) return default;
        return rd.UniformSetCreate(new Godot.Collections.Array<RDUniform>
        {
            Storage(0, _placedBuffer),
            Storage(1, b.MemberBuffer),
            Storage(2, instances),
            Storage(3, commands),
            Storage(4, _counterBuffer),
        }, _gatherShader, 0);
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
