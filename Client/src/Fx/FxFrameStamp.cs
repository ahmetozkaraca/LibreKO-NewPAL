namespace LibreKO;

public sealed class FxFrameStamp
{
    public const int Never = -1;

    private int _frame;
    private bool _open;

    public int Stamp => _frame;

    public void Begin()
    {
        _frame++;
        _open = true;
    }

    public void End() => _open = false;

    public void Invalidate() => _frame++;

    public bool Fresh(int stamp) => _open && stamp == _frame;
}
