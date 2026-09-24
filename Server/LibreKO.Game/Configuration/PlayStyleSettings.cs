namespace LibreKO.Game.Configuration;

public class PlayStyleSettings
{
    public bool Enabled { get; set; }

    public int CrowdControlImmunitySeconds { get; set; }

    public int ResistHalvingPoint { get; set; } = 100;

    public bool DividesTrueDamageAgainstPlayers { get; set; } = true;
}
