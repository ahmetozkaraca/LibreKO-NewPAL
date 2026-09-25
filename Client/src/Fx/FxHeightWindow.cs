using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public sealed class FxHeightWindow
{
    public const int Size = 128;
    public const float CellSize = 1f;
    public const float Missing = -1e9f;
    public const int RecentreSlack = Size / 8;

    private readonly Queue<(int X, int Z)> _pending = new();

    public float[] Heights { get; } = new float[Size * Size];
    public int OriginX { get; private set; }
    public int OriginZ { get; private set; }
    public bool Active { get; private set; }
    public int Pending => _pending.Count;

    public FxHeightWindow() => Array.Fill(Heights, Missing);

    public static int Wrap(int cell) => (cell % Size + Size) % Size;

    public static int CellOf(float world) => Mathf.FloorToInt(world / CellSize);

    public float At(int cellX, int cellZ) => Heights[Wrap(cellZ) * Size + Wrap(cellX)];

    public bool Contains(int cellX, int cellZ) =>
        cellX >= OriginX && cellX < OriginX + Size && cellZ >= OriginZ && cellZ < OriginZ + Size;

    public void Reset()
    {
        Active = false;
        _pending.Clear();
        Array.Fill(Heights, Missing);
    }

    public bool Recentre(float worldX, float worldZ)
    {
        int nx = CellOf(worldX) - Size / 2;
        int nz = CellOf(worldZ) - Size / 2;
        int dx = nx - OriginX, dz = nz - OriginZ;
        if (Active && Math.Abs(dx) <= RecentreSlack && Math.Abs(dz) <= RecentreSlack) return false;
        bool full = !Active || Math.Abs(dx) >= Size || Math.Abs(dz) >= Size;
        int ox = OriginX, oz = OriginZ;
        OriginX = nx;
        OriginZ = nz;
        Active = true;
        if (full)
        {
            _pending.Clear();
            Array.Fill(Heights, Missing);
            for (int z = nz; z < nz + Size; z++)
                for (int x = nx; x < nx + Size; x++) _pending.Enqueue((x, z));
            return true;
        }
        for (int z = nz; z < nz + Size; z++)
            for (int x = nx; x < nx + Size; x++)
            {
                if (x >= ox && x < ox + Size && z >= oz && z < oz + Size) continue;
                Heights[Wrap(z) * Size + Wrap(x)] = Missing;
                _pending.Enqueue((x, z));
            }
        return true;
    }

    public int Fill(int budget, Func<float, float, float?> sample)
    {
        int filled = 0;
        while (filled < budget && _pending.TryDequeue(out var cell))
        {
            if (!Contains(cell.X, cell.Z)) continue;
            float? h = sample(cell.X * CellSize, cell.Z * CellSize);
            Heights[Wrap(cell.Z) * Size + Wrap(cell.X)] = h ?? Missing;
            filled++;
        }
        return filled;
    }
}
