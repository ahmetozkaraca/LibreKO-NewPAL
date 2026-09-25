using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class ItemShineDriver : Node, IFxCapped
{
    public const int PerCharacter = 8;
    public const float Range = 45f;

    private static readonly FxCapList Cap = new();

    public readonly List<(int Index, Material? Original, StandardMaterial3D Shine)> Surfaces = new();
    public Mesh? SourceMesh;
    public int Level;
    public int PartIndex;
    private MeshInstance3D? _mesh;
    private bool _allowed = true;
    private bool _forcedFar;
    private bool _capForced;
    private int _capSlot = -1;

    int IFxCapped.CapSlot { get => _capSlot; set => _capSlot = value; }
    Vector3 IFxCapped.CapPosition => IsInstanceValid(_mesh) ? FxFollow.Global(_mesh!).Origin : Vector3.Zero;
    bool IFxCapped.CapForced => _capForced;
    bool IFxCapped.CapExcluded => _forcedFar || !IsInstanceValid(_mesh);

    public void Restore(MeshInstance3D mesh)
    {
        foreach (var s in Surfaces)
            if (s.Index < mesh.GetSurfaceOverrideMaterialCount() && mesh.GetSurfaceOverrideMaterial(s.Index) == s.Shine)
                mesh.SetSurfaceOverrideMaterial(s.Index, s.Original);
        Surfaces.Clear();
    }

    public void SetDetail(bool near) => _forcedFar = !near;

    internal static void Select(Vector3 eye) => Cap.Select(eye, CrowdSettings.DetailedCharacters * PerCharacter, Range);

    void IFxCapped.SetCapAllowed(bool allowed)
    {
        if (_allowed == allowed || !IsInstanceValid(_mesh)) return;
        _allowed = allowed;
        foreach (var s in Surfaces)
        {
            if (s.Index >= _mesh!.GetSurfaceOverrideMaterialCount()) continue;
            var current = _mesh.GetSurfaceOverrideMaterial(s.Index);
            if (allowed && current == s.Original) _mesh.SetSurfaceOverrideMaterial(s.Index, s.Shine);
            else if (!allowed && current == s.Shine) _mesh.SetSurfaceOverrideMaterial(s.Index, s.Original);
        }
    }

    public override void _EnterTree()
    {
        _mesh = GetParentOrNull<MeshInstance3D>();
        var body = FxSystem.LocalBody;
        _capForced = _mesh == null || !FxSystem.InMainView(_mesh)
            || (body != null && IsInstanceValid(body) && body.IsAncestorOf(_mesh));
        Cap.Add(this);
    }

    public override void _ExitTree()
    {
        Cap.Remove(this);
        if (_mesh != null && IsInstanceValid(_mesh)) Restore(_mesh);
        _mesh = null;
    }
}
