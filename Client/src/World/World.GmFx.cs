using Godot;
using LibreKO.Network;

namespace LibreKO;

public partial class World
{
    private const int GmAuraFxId = 32160;

    private void GmFxInit()
    {
        Net.I.GmFxEvent += ApplyGmFx;
        ApplyGmFx(_myId, Net.I.GmFxVisible(_myId, _isGm));
    }

    private void GmFxDispose() => Net.I.GmFxEvent -= ApplyGmFx;

    private void ApplyGmFx(int id, bool enabled)
    {
        Node3D? body = null;
        bool isGm = false;
        if (id == _myId) { body = _self; isGm = _isGm; }
        else if (_ents.TryGetValue(id, out var ent)) { body = ent.Body; isGm = ent.IsGm; }
        if (body != null) SetGmAura(body, enabled && isGm);
    }

    internal static void SetGmAura(Node3D body, bool enabled)
    {
        FxInstance? current = null;
        foreach (var child in body.Kids())
            if (child is FxInstance { Group: FxGroup.GmAura } aura) current = aura;
        if (current != null)
        {
            if (enabled) return;
            Fx.Recycle(current);
        }
        if (!enabled || Fx.NameForId(GmAuraFxId) is not { } fxName) return;
        if (Fx.Spawn(fxName, body, Vector3.Zero) is not FxInstance spawned) return;
        spawned.Group = FxGroup.GmAura;
        spawned.MarkPersistent();
        spawned.Pin(body, body.FindFirst<Skeleton3D>() ?? body, Vector3.Zero, Vector3.Back);
    }
}
