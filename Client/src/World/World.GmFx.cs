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
        if (id == _myId)
        {
            if (_self != null) SetGmAura(_self, enabled && _isGm);
            DressSelfCape();
            return;
        }

        if (!_ents.TryGetValue(id, out var ent)) return;
        ent.IsGm = enabled;
        if (ent.Body == null) return;
        SetGmAura(ent.Body, enabled);
        DressCape(ent.Body, ent.CapeId, ent.CapeR, ent.CapeG, ent.CapeB, ent.IsGm, ent.Race);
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
