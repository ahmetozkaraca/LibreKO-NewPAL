using Godot;

namespace LibreKO;

public readonly record struct FxCell(int X, int Z)
{
    public const float Size = 64f;

    public static FxCell Of(Vector3 at) => new(Mathf.FloorToInt(at.X / Size), Mathf.FloorToInt(at.Z / Size));
}
