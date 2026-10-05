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

    public string Clan => _plate?.ClanText ?? "";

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

    public void Drive(Vector3 origin, float alpha)
    {
        if (_plate != null) PlateBatch.Drive(_plate, origin, alpha);
    }

    public void DriveAt(Vector3 anchor, float alpha)
    {
        if (_plate != null) PlateBatch.DriveAt(_plate, anchor, alpha);
    }
}
