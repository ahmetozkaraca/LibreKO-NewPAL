using Godot;

namespace LibreKO;

public sealed class FxSlots
{
    public const int InitialCapacity = 256;

    public Transform3D[] World = new Transform3D[InitialCapacity];
    public Vector3[] Drift = new Vector3[InitialCapacity];
    public float[] Spawn = new float[InitialCapacity];
    public float[] Alpha = new float[InitialCapacity];
    public float[] Density = new float[InitialCapacity];
    public float[] Radius = new float[InitialCapacity];
    public bool[] Shown = new bool[InitialCapacity];

    private int[] _free = new int[InitialCapacity];
    private int _freeCount;
    private int _highWater;

    public int Count { get; private set; }

    public int Capacity => World.Length;

    public int Allocate()
    {
        int slot = _freeCount > 0 ? _free[--_freeCount] : _highWater++;
        if (slot >= World.Length) Grow();
        World[slot] = Transform3D.Identity;
        Drift[slot] = Vector3.Zero;
        Spawn[slot] = 0f;
        Alpha[slot] = 1f;
        Density[slot] = 1f;
        Radius[slot] = 0f;
        Shown[slot] = false;
        Count++;
        return slot;
    }

    public void Release(int slot)
    {
        Shown[slot] = false;
        if (_freeCount == _free.Length) System.Array.Resize(ref _free, _free.Length * 2);
        _free[_freeCount++] = slot;
        Count--;
    }

    private void Grow()
    {
        int size = World.Length * 2;
        System.Array.Resize(ref World, size);
        System.Array.Resize(ref Drift, size);
        System.Array.Resize(ref Spawn, size);
        System.Array.Resize(ref Alpha, size);
        System.Array.Resize(ref Density, size);
        System.Array.Resize(ref Radius, size);
        System.Array.Resize(ref Shown, size);
    }
}
