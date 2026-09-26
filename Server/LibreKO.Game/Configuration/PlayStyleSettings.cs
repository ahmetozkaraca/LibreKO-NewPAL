using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;

namespace LibreKO.Game.Configuration;

public class PlayStyleSettings
{
    public bool Enabled { get; set; }

    public int CrowdControlImmunitySeconds { get; set; }

    public int ResistHalvingPoint { get; set; } = 100;

    public bool DividesTrueDamageAgainstPlayers { get; set; } = true;

    public OpeningSettings Openings { get; set; } = new();

    public Dictionary<CatalogClass, AttackStat> AttackStats { get; set; } = new();

    public SpellSettings Spells { get; set; } = new();
}

public class SpellSettings
{
    private const int WholePercent = 100;

    public double StaffCoefficient { get; set; }

    public int FarPercent { get; set; } = 100;

    public int FieldTicksPerSecond { get; set; } = 2;

    public int FieldPlayerPercent { get; set; } = 100;

    public short HitOf(CatalogSpell spell) => spell.Far ? (short)(spell.Hit * FarPercent / WholePercent) : spell.Hit;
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
