using Godot;

namespace LibreKO;

internal sealed class Plate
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
    public int Slot = -1;
}
