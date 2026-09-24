namespace LibreKO.Game.Catalog;

public interface IContentCatalogSource
{
    ContentCatalog? Current { get; }
}
