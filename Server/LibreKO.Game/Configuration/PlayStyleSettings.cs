namespace LibreKO.Game.Configuration;

public class PlayStyleSettings
{
    public bool Enabled { get; set; }

    public int CrowdControlImmunitySeconds { get; set; }

    public int ResistHalvingPoint { get; set; } = 100;

    public bool DividesTrueDamageAgainstPlayers { get; set; } = true;

    public OpeningSettings Openings { get; set; } = new();
}

public class OpeningSettings
{
    public short HitPerCondition { get; set; }

    public int MaxConditions { get; set; }

    public int BehindArcDegrees { get; set; }

    public int AmbushSeconds { get; set; }

    public int RiposteSeconds { get; set; }

    public int TumbleSeconds { get; set; }
}
