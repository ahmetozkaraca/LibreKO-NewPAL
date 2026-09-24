namespace LibreKO.Game.Catalog;

internal interface IContentCatalogSource
{
    ContentCatalog? Current { get; }
}
