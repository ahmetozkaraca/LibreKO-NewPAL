using Godot;

namespace LibreKO;

internal readonly record struct FxPartRecord(ShaderMaterial Material, Mesh Mesh, float End)
{
    public FxBucket? Bucket { get; init; }
    public int Id { get; init; } = -1;
}
