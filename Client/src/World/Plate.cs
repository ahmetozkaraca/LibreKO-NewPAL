using Godot;

namespace LibreKO;

internal sealed class Plate
{
    public Plate(PlateLabel label) => Label = label;

    public PlateLabel Label { get; }
    public Node3D? Parent;
    public float LocalY;
    public string NameText = "";
    public string TitleText = "";
    public string ClanText = "";
    public PlateAtlas.Entry? Name;
    public PlateAtlas.Entry? Title;
    public PlateAtlas.Entry? Clan;
    public Color Tint = Colors.White;
    public float Hp = PlateRules.NoHp;
    public bool Registered;
    public bool Driven;
    public int ListIndex = -1;
    public int QueuedSerial = -1;
    public Vector3 Anchor;
    public float Alpha = 1f;
    public bool ShowName;
    public bool ShowHp;
}
