using System;
using Godot;

namespace LibreKO;

internal sealed class FxBucket
{
    public readonly FxBucketRecords Records = new();
    public readonly FxBucketKey Key;
    public bool Dirty;
    public double EmptySince;
    private readonly Rid _multimesh;
    private readonly Rid _instance;
    private Rid _buffer;
    private float[]? _fallback;
    private int _allocated;
    private int _visible = -1;
    private bool _shown;

    public FxBucket(FxBucketKey key, Mesh mesh)
    {
        Key = key;
        _multimesh = RenderingServer.MultimeshCreate();
        RenderingServer.MultimeshSetMesh(_multimesh, mesh.GetRid());
        _instance = RenderingServer.InstanceCreate2(_multimesh, key.Scenario);
        RenderingServer.InstanceGeometrySetMaterialOverride(_instance, key.Material.GetRid());
        RenderingServer.InstanceGeometrySetCastShadowsSetting(_instance, RenderingServer.ShadowCastingSetting.Off);
        RenderingServer.InstanceSetLayerMask(_instance, FxShading.LayerBit);
        RenderingServer.InstanceSetVisible(_instance, false);
    }

    public void Flush(FxSlots slots, RenderingDevice? device, double now)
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
        Records.Write(slots);
        if (device == null || !_buffer.IsValid) UploadFallback();
        else FxUpload.Send(device, _buffer, Records.Bytes, Records.Plan());
        Records.Uploaded();
        if (_visible != Records.Count)
        {
            _visible = Records.Count;
            RenderingServer.MultimeshSetVisibleInstances(_multimesh, _visible);
        }
        if (Records.BoundsChanged) RenderingServer.MultimeshSetCustomAabb(_multimesh, Records.Bounds);
        if (Records.Count == 0 && _shown) EmptySince = now;
        Show(Records.Count > 0);
    }

    public void Free()
    {
        RenderingServer.FreeRid(_instance);
        RenderingServer.FreeRid(_multimesh);
    }

    private void UploadFallback()
    {
        int floats = Records.Capacity * FxBucketRecords.Stride;
        if (_fallback == null || _fallback.Length != floats) _fallback = new float[floats];
        Buffer.BlockCopy(Records.Bytes, 0, _fallback, 0, Records.Bytes.Length);
        RenderingServer.MultimeshSetBuffer(_multimesh, _fallback);
    }

    private void Show(bool shown)
    {
        if (_shown == shown) return;
        _shown = shown;
        RenderingServer.InstanceSetVisible(_instance, shown);
    }
}
