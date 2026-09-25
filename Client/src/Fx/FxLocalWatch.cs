using Godot;

namespace LibreKO;

public struct FxLocalWatch
{
    private bool _settled;

    public Transform3D Local { get; private set; }

    public bool Moving { get; private set; }

    public readonly bool ReadsEveryFrame => Moving || !_settled;

    public void Start(Transform3D local, bool moving)
    {
        Local = local;
        Moving = moving;
        _settled = false;
    }

    public Transform3D Seen(Transform3D current)
    {
        if (current == Local) return current;
        Moving = true;
        Local = current;
        return current;
    }

    public void Settle(Transform3D current)
    {
        Seen(current);
        _settled = true;
    }
}
