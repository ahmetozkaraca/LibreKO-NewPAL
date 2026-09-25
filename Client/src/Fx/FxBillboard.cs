using Godot;

namespace LibreKO;

public partial class FxBillboard : MeshInstance3D
{
    public static System.Func<float, float, float?>? GroundHeight;
}
