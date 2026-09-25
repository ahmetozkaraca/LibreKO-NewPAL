using Godot;

namespace LibreKO;

internal sealed class Plate : IQueuedPlate
{
    public Plate(PlateLabel label) => Label = label;

    public PlateLabel Label { get; }
    public float LocalY;
    public string NameText = "";
    public string TitleText = "";
    public string ClanText = "";
    public PlateAtlas.Entry? Name;
    public PlateAtlas.Entry? Title;
    public PlateAtlas.Entry? Clan;
    public Color Tint = Colors.White;
    public bool Registered;
    public int QueuedSerial { get; set; } = -1;
    public Vector3 Anchor;
    public float Alpha = 1f;
}
