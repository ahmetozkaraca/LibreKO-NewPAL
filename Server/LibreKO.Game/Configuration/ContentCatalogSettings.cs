namespace LibreKO.Game.Configuration;

public class ContentCatalogSettings
{
    public static readonly string DefaultDirectory = Path.Combine("Seed", "Catalog");

    public bool Enabled { get; set; }

    public string Directory { get; set; } = DefaultDirectory;
}
