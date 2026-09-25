using Godot;

namespace LibreKO;

internal readonly record struct FxBucketKey(Rid Scenario, ShaderMaterial Material, FxCell Cell);
