using System;
using Godot;

namespace LibreKO;

public sealed class PlateAtlasLayout
{
    public const int CellPx = 16;
    private const int WordBits = 64;

    private readonly int _columns;
    private readonly int _words;
    private readonly ulong[] _used;

    public PlateAtlasLayout(int width, int height, int rowHeight)
    {
        RowHeight = Math.Max(1, rowHeight);
        _columns = width / CellPx;
        Rows = height / RowHeight;
        _words = (_columns + WordBits - 1) / WordBits;
        _used = new ulong[Rows * _words];
    }

    public int RowHeight { get; }
    public int Rows { get; }

    public bool TryAllocate(int width, out Rect2I rect)
    {
        int cells = (width + CellPx - 1) / CellPx;
        rect = default;
        if (cells <= 0 || cells > _columns) return false;
        for (int row = 0; row < Rows; row++)
        {
            int run = 0;
            for (int col = 0; col < _columns; col++)
            {
                run = Used(row, col) ? 0 : run + 1;
                if (run < cells) continue;
                int first = col - cells + 1;
                Mark(row, first, cells, true);
                rect = new Rect2I(first * CellPx, row * RowHeight, cells * CellPx, RowHeight);
                return true;
            }
        }
        return false;
    }

    public void Free(Rect2I rect)
    {
        int row = rect.Position.Y / RowHeight;
        if (row < 0 || row >= Rows) return;
        Mark(row, rect.Position.X / CellPx, rect.Size.X / CellPx, false);
    }

    public void Reset() => Array.Clear(_used);

    private bool Used(int row, int col) => (_used[row * _words + col / WordBits] & (1UL << (col % WordBits))) != 0;

    private void Mark(int row, int first, int cells, bool used)
    {
        for (int col = first; col < first + cells && col < _columns; col++)
        {
            ref ulong word = ref _used[row * _words + col / WordBits];
            ulong bit = 1UL << (col % WordBits);
            word = used ? word | bit : word & ~bit;
        }
    }
}
