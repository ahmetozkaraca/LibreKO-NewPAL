using Godot;

namespace LibreKO;

public partial class PlateLabel : Label3D
{
    internal Plate Plate { get; }

    public PlateLabel()
    {
        Plate = new Plate(this);
        SetNotifyLocalTransform(true);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationLocalTransformChanged) Plate.LocalY = Position.Y;
    }

    public override void _EnterTree() => PlateBatch.Register(Plate);

    public override void _ExitTree() => PlateBatch.Unregister(Plate);
}
