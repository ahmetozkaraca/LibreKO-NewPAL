using Godot;

namespace LibreKO;

public partial class PlateLabel : Label3D
{
    internal Plate Plate { get; }

    public PlateLabel() => Plate = new Plate(this);

    public override void _EnterTree() => PlateBatch.Register(Plate);

    public override void _ExitTree() => PlateBatch.Unregister(Plate);
}
