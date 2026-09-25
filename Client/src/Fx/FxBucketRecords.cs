using System;
using System.Runtime.InteropServices;
using Godot;

namespace LibreKO;

public readonly record struct FxUploadPlan(int From, int Count, bool Whole)
{
    public bool Empty => Count == 0;
}

public sealed class FxBucketRecords
{
    public const int ColorOffset = 12;
    public const int CustomOffset = 16;
    public const int Stride = 20;
    public const int StrideBytes = Stride * sizeof(float);
    public const int InitialCapacity = 64;
    public const int ShrinkRatio = 4;
    public const int BoundsRefreshWrites = 32;
    public const int UploadChunk = 16;
    public const float WholeUploadShare = 0.5f;

    private int[] _slot = new int[InitialCapacity];
    private float[] _scale = new float[InitialCapacity];
    private float[] _seed = new float[InitialCapacity];
    private int[] _idAt = new int[InitialCapacity];
    private bool[] _dirty = new bool[InitialCapacity];
    private int[] _dirtyList = new int[InitialCapacity];
    private int _dirtyCount;
    private int[] _indexOf = new int[InitialCapacity];
    private int[] _freeIds = new int[InitialCapacity];
    private int _freeIdCount;
    private int _nextId;
    private int _writes;

    public byte[] Bytes { get; private set; } = new byte[InitialCapacity * StrideBytes];
    public Span<float> Data => MemoryMarshal.Cast<byte, float>(Bytes.AsSpan());
    public int Count { get; private set; }
    public int Capacity => Bytes.Length / StrideBytes;
    public bool Reallocated { get; private set; } = true;
    public int DirtyFrom { get; private set; }
    public int DirtyTo { get; private set; }
    public Aabb Bounds { get; private set; }
    public bool BoundsChanged { get; private set; }

    public bool HasChanges => _dirtyCount > 0 || Reallocated;

    public int Add(int slot, float scale, float seed)
    {
        int id = _freeIdCount > 0 ? _freeIds[--_freeIdCount] : _nextId++;
        if (id >= _indexOf.Length) Array.Resize(ref _indexOf, _indexOf.Length * 2);
        if (Count == Capacity) Resize(Capacity * 2);
        int index = Count++;
        _slot[index] = slot;
        _scale[index] = scale;
        _seed[index] = seed;
        _idAt[index] = id;
        _indexOf[id] = index;
        MarkDirty(index);
        return id;
    }

    public void Remove(int id)
    {
        int index = _indexOf[id];
        int last = --Count;
        if (index != last)
        {
            _slot[index] = _slot[last];
            _scale[index] = _scale[last];
            _seed[index] = _seed[last];
            int moved = _idAt[last];
            _idAt[index] = moved;
            _indexOf[moved] = index;
            MarkDirty(index);
        }
        if (_freeIdCount == _freeIds.Length) Array.Resize(ref _freeIds, _freeIds.Length * 2);
        _freeIds[_freeIdCount++] = id;
        if (Capacity > InitialCapacity && Count * ShrinkRatio < Capacity)
            Resize(Mathf.Max(InitialCapacity, Mathf.NearestPo2(Mathf.Max(1, Count * 2))));
    }

    public void Touch(int id) => MarkDirty(_indexOf[id]);

    public int SlotOf(int id) => _slot[_indexOf[id]];

    public int Write(FxSlots slots)
    {
        int written = 0;
        int from = int.MaxValue, to = 0;
        bool full = Reallocated;
        bool refresh = full || ++_writes >= BoundsRefreshWrites || Count == 0;
        var bounds = refresh ? new Aabb() : Bounds;
        bool haveBounds = !refresh;
        var buffer = Data;
        if (full)
        {
            for (int i = 0; i < Count; i++) Pack(buffer, slots, i, ref bounds, ref haveBounds);
            written = Count;
            from = 0;
            to = Count;
        }
        else
        {
            for (int k = 0; k < _dirtyCount; k++)
            {
                int i = _dirtyList[k];
                if (i >= Count) continue;
                Pack(buffer, slots, i, ref bounds, ref haveBounds);
                written++;
                if (i < from) from = i;
                if (i + 1 > to) to = i + 1;
            }
            if (refresh)
                for (int i = 0; i < Count; i++) Include(slots, _slot[i], ref bounds, ref haveBounds);
        }
        for (int k = 0; k < _dirtyCount; k++) _dirty[_dirtyList[k]] = false;
        _dirtyCount = 0;
        if (refresh) _writes = 0;
        DirtyFrom = written > 0 ? from : 0;
        DirtyTo = written > 0 ? to : 0;
        BoundsChanged = bounds != Bounds;
        Bounds = bounds;
        return written;
    }

    public FxUploadPlan Plan()
    {
        if (Reallocated || (DirtyTo - DirtyFrom) > Count * WholeUploadShare) return new FxUploadPlan(0, Count, true);
        if (DirtyTo <= DirtyFrom) return new FxUploadPlan(0, 0, false);
        int from = DirtyFrom / UploadChunk * UploadChunk;
        int span = Mathf.Min(Mathf.NearestPo2(Mathf.Max(DirtyTo - from, UploadChunk)), Capacity);
        if (from + span > Capacity) from = Capacity - span;
        return new FxUploadPlan(from, span, false);
    }

    public void Uploaded() => Reallocated = false;

    private void Pack(Span<float> buffer, FxSlots slots, int index, ref Aabb bounds, ref bool haveBounds)
    {
        int slot = _slot[index];
        int at = index * Stride;
        var t = slots.World[slot];
        buffer[at] = t.Basis.Column0.X;
        buffer[at + 1] = t.Basis.Column1.X;
        buffer[at + 2] = t.Basis.Column2.X;
        buffer[at + 3] = t.Origin.X;
        buffer[at + 4] = t.Basis.Column0.Y;
        buffer[at + 5] = t.Basis.Column1.Y;
        buffer[at + 6] = t.Basis.Column2.Y;
        buffer[at + 7] = t.Origin.Y;
        buffer[at + 8] = t.Basis.Column0.Z;
        buffer[at + 9] = t.Basis.Column1.Z;
        buffer[at + 10] = t.Basis.Column2.Z;
        buffer[at + 11] = t.Origin.Z;
        var drift = slots.Drift[slot];
        buffer[at + ColorOffset] = drift.X;
        buffer[at + ColorOffset + 1] = drift.Y;
        buffer[at + ColorOffset + 2] = drift.Z;
        buffer[at + ColorOffset + 3] = slots.Density[slot];
        buffer[at + CustomOffset] = slots.Spawn[slot];
        buffer[at + CustomOffset + 1] = _scale[index];
        buffer[at + CustomOffset + 2] = slots.Shown[slot] ? slots.Alpha[slot] : 0f;
        buffer[at + CustomOffset + 3] = _seed[index];
        Include(slots, slot, ref bounds, ref haveBounds);
    }

    private static void Include(FxSlots slots, int slot, ref Aabb bounds, ref bool haveBounds)
    {
        if (!slots.Shown[slot]) return;
        float r = slots.Radius[slot];
        var box = new Aabb(slots.World[slot].Origin - new Vector3(r, r, r), new Vector3(r, r, r) * 2f);
        bounds = haveBounds ? bounds.Merge(box) : box;
        haveBounds = true;
    }

    private void MarkDirty(int index)
    {
        if (_dirty[index]) return;
        _dirty[index] = true;
        _dirtyList[_dirtyCount++] = index;
    }

    private void Resize(int capacity)
    {
        var bytes = new byte[capacity * StrideBytes];
        Array.Copy(Bytes, bytes, Mathf.Min(Bytes.Length, bytes.Length));
        Bytes = bytes;
        Array.Resize(ref _slot, capacity);
        Array.Resize(ref _scale, capacity);
        Array.Resize(ref _seed, capacity);
        Array.Resize(ref _idAt, capacity);
        var dirty = new bool[capacity];
        int kept = 0;
        for (int k = 0; k < _dirtyCount; k++)
            if (_dirtyList[k] < capacity) _dirtyList[kept++] = _dirtyList[k];
        _dirtyCount = kept;
        Array.Resize(ref _dirtyList, capacity);
        for (int k = 0; k < _dirtyCount; k++) dirty[_dirtyList[k]] = true;
        _dirty = dirty;
        Reallocated = true;
    }
}
