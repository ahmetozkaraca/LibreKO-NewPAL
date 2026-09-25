using Godot;

namespace LibreKO;

public sealed class FxBucketRecords
{
    public const int ColorOffset = 12;
    public const int CustomOffset = 16;
    public const int Stride = 20;
    private const int InitialCapacity = 16;

    private int[] _slot = new int[InitialCapacity];
    private float[] _scale = new float[InitialCapacity];
    private float[] _seed = new float[InitialCapacity];
    private float[] _density = new float[InitialCapacity];
    private int[] _idAt = new int[InitialCapacity];
    private int[] _indexOf = new int[InitialCapacity];
    private int[] _freeIds = new int[InitialCapacity];
    private int _freeIdCount;
    private int _nextId;
    private float[] _sortKeys = new float[InitialCapacity];
    private int[] _order = new int[InitialCapacity];

    public int Count { get; private set; }

    public int Add(int slot, float scale, float seed, float density)
    {
        int id = _freeIdCount > 0 ? _freeIds[--_freeIdCount] : _nextId++;
        if (id >= _indexOf.Length) System.Array.Resize(ref _indexOf, _indexOf.Length * 2);
        if (Count == _slot.Length) GrowRecords();
        int index = Count++;
        _slot[index] = slot;
        _scale[index] = scale;
        _seed[index] = seed;
        _density[index] = density;
        _idAt[index] = id;
        _indexOf[id] = index;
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
            _density[index] = _density[last];
            int moved = _idAt[last];
            _idAt[index] = moved;
            _indexOf[moved] = index;
        }
        if (_freeIdCount == _freeIds.Length) System.Array.Resize(ref _freeIds, _freeIds.Length * 2);
        _freeIds[_freeIdCount++] = id;
    }

    public int SlotOf(int id) => _slot[_indexOf[id]];

    public int Pack(FxSlots slots, float[] buffer, Vector3 eye, bool backToFront, out Aabb bounds)
    {
        int shown = 0;
        for (int i = 0; i < Count; i++)
        {
            int slot = _slot[i];
            if (!slots.Shown[slot]) continue;
            _order[shown] = i;
            _sortKeys[shown] = -slots.World[slot].Origin.DistanceSquaredTo(eye);
            shown++;
        }
        if (backToFront && shown > 1) System.Array.Sort(_sortKeys, _order, 0, shown);
        bounds = new Aabb();
        for (int k = 0; k < shown; k++)
        {
            int i = _order[k];
            int slot = _slot[i];
            Write(buffer, k * Stride, slots, slot, _scale[i], _seed[i], _density[i]);
            float r = slots.Radius[slot];
            var box = new Aabb(slots.World[slot].Origin - new Vector3(r, r, r), new Vector3(r, r, r) * 2f);
            bounds = k == 0 ? box : bounds.Merge(box);
        }
        return shown;
    }

    private static void Write(float[] buffer, int at, FxSlots slots, int slot, float scale, float seed, float density)
    {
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
        buffer[at + ColorOffset + 3] = slots.Density[slot] * density;
        buffer[at + CustomOffset] = slots.Spawn[slot];
        buffer[at + CustomOffset + 1] = scale;
        buffer[at + CustomOffset + 2] = slots.Alpha[slot];
        buffer[at + CustomOffset + 3] = seed;
    }

    private void GrowRecords()
    {
        int size = _slot.Length * 2;
        System.Array.Resize(ref _slot, size);
        System.Array.Resize(ref _scale, size);
        System.Array.Resize(ref _seed, size);
        System.Array.Resize(ref _density, size);
        System.Array.Resize(ref _idAt, size);
        System.Array.Resize(ref _sortKeys, size);
        System.Array.Resize(ref _order, size);
    }
}
