using Godot;

namespace LibreKO;

public sealed class PlateStack
{
    private readonly Plate? _plate;

    public PlateStack(Label3D name)
    {
        _plate = (name as PlateLabel)?.Plate;
        if (_plate != null) PlateBatch.SyncName(_plate);
    }

    public void SetTitle(string text)
    {
        if (_plate == null) return;
        PlateBatch.SyncName(_plate);
        PlateBatch.SetTitle(_plate, text);
    }

    public void SetClan(string text)
    {
        if (_plate == null) return;
        PlateBatch.SyncName(_plate);
        PlateBatch.SetClan(_plate, text);
    }

    public void Refresh()
    {
        if (_plate != null) PlateBatch.SyncName(_plate);
    }

    public void SetHp(float fraction)
    {
        if (_plate != null) _plate.Hp = Mathf.Clamp(fraction, 0f, 1f);
    }

    public void Drive(Vector3 origin, float alpha, bool showName, bool showHp)
    {
        if (_plate != null) PlateBatch.Drive(_plate, origin, alpha, showName, showHp);
    }
}
