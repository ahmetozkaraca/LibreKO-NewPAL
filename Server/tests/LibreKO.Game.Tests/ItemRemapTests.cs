using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class ItemRemapTests : IDisposable
{
    private const int Sword = 120010000;
    private const int Potion = 389010000;
    private const int RetailSword = 120050000;
    private const int RetailPotion = 389011000;
    private const int RetailTrinket = 390001000;
    private const int UnlistedItem = 999999000;

    private readonly string _contentRoot = Path.Combine(Path.GetTempPath(), "libreko-remap-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<int, ItemData> _items = new()
    {
        [Sword] = new ItemData { Num = Sword },
        [Potion] = new ItemData { Num = Potion },
        [RetailSword] = new ItemData { Num = RetailSword },
        [InventoryConstants.ItemGold] = new ItemData { Num = InventoryConstants.ItemGold },
    };

    public void Dispose()
    {
        if (Directory.Exists(_contentRoot))
            Directory.Delete(_contentRoot, recursive: true);
    }

    [Fact]
    public void ARemappedItemResolvesToItsReplacement()
    {
        var filter = Catalog($"[{{ \"From\": {RetailSword}, \"To\": {Sword}, \"Name\": \"Old sword\" }}]");

        filter.Resolve(RetailSword).Should().Be(Sword);
        filter.IsRetired(RetailSword).Should().BeFalse();
    }

    [Fact]
    public void ARetiredItemResolvesToNothing()
    {
        var filter = Catalog($"[{{ \"From\": {RetailTrinket}, \"To\": 0 }}]");

        filter.Resolve(RetailTrinket).Should().Be(ContentCatalog.NoReplacement);
        filter.IsRetired(RetailTrinket).Should().BeTrue();
    }

    [Fact]
    public void AKeptItemResolvesToItselfAndAnUnlistedOneToNothing()
    {
        var filter = Catalog($"[{{ \"From\": {RetailPotion}, \"To\": {Potion} }}]");

        filter.Resolve(Sword).Should().Be(Sword);
        filter.Resolve(UnlistedItem).Should().Be(ContentCatalog.NoReplacement);
        filter.IsRetired(UnlistedItem).Should().BeFalse();
    }

    [Fact]
    public void TheRemapFileIsOptional()
    {
        var filter = Catalog(remap: null);

        filter.Resolve(Potion).Should().Be(Potion);
        filter.Resolve(RetailSword).Should().Be(ContentCatalog.NoReplacement);
    }

    [Fact]
    public void AnOffCatalogResolvesEveryItemToItself()
    {
        var filter = Filter(enabled: false);
        filter.FilterItems(_items);

        filter.Resolve(RetailSword).Should().Be(RetailSword);
        filter.Resolve(UnlistedItem).Should().Be(UnlistedItem);
        filter.IsRetired(RetailSword).Should().BeFalse();
    }

    [Fact]
    public void VirtualRewardItemsStayInTheGameWithoutBeingListed()
    {
        var filter = Filter(enabled: true);
        WriteItems($"[{{ \"Id\": {Sword} }}]");

        var kept = filter.FilterItems(_items);

        kept.Keys.Should().BeEquivalentTo([Sword, InventoryConstants.ItemGold]);
        filter.Resolve(InventoryConstants.ItemGold).Should().Be(InventoryConstants.ItemGold);
        filter.Resolve(InventoryConstants.ItemExperience).Should().Be(InventoryConstants.ItemExperience);
    }

    [Fact]
    public void AReplacementTheCatalogDoesNotKeepIsRefused()
    {
        var load = () => Catalog($"[{{ \"From\": {RetailSword}, \"To\": {UnlistedItem} }}]");

        load.Should().Throw<InvalidOperationException>().WithMessage($"*{ContentCatalog.RemapFile}*{UnlistedItem}*");
    }

    [Fact]
    public void RemappingAKeptItemIsRefused()
    {
        var load = () => Catalog($"[{{ \"From\": {Sword}, \"To\": {Potion} }}]");

        load.Should().Throw<InvalidOperationException>().WithMessage($"*{ContentCatalog.RemapFile}*{Sword}*");
    }

    [Fact]
    public void RemappingAnItemTwiceIsRefused()
    {
        var load = () => Catalog(
            $"[{{ \"From\": {RetailSword}, \"To\": {Sword} }}, {{ \"From\": {RetailSword}, \"To\": 0 }}]");

        load.Should().Throw<InvalidOperationException>().WithMessage($"*{RetailSword}*{ContentCatalog.RemapFile}*");
    }

    [Fact]
    public void AnInvalidRemapFileIsRefusedByName()
    {
        var load = () => Catalog("[{ \"From\": ");

        load.Should().Throw<InvalidOperationException>().WithMessage($"*{ContentCatalog.RemapFile}*");
    }

    [Fact]
    public void AGmIsToldWhatARemovedItemBecame()
    {
        var filter = Catalog($"[{{ \"From\": {RetailSword}, \"To\": {Sword} }}, {{ \"From\": {RetailTrinket}, \"To\": 0 }}]");

        RemovedItemNotice.For(filter, Sword).Should().BeNull();
        RemovedItemNotice.For(filter, RetailSword).Should().Contain(RetailSword.ToString()).And.Contain(Sword.ToString());
        RemovedItemNotice.For(filter, RetailTrinket).Should().Contain(RetailTrinket.ToString());
    }

    private CatalogContentFilter Catalog(string? remap)
    {
        WriteItems($"[{{ \"Id\": {Sword} }}, {{ \"Id\": {Potion} }}]");
        if (remap != null)
            File.WriteAllText(Path.Combine(CatalogFolder, ContentCatalog.RemapFile), remap);

        var filter = Filter(enabled: true);
        filter.FilterItems(_items);
        return filter;
    }

    private string CatalogFolder => Path.Combine(_contentRoot, ContentCatalogSettings.DefaultDirectory);

    private CatalogContentFilter Filter(bool enabled)
    {
        var settings = new GameServerSettings();
        settings.Catalog.Enabled = enabled;
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(_contentRoot);
        return new CatalogContentFilter(
            Options.Create(settings), environment, NullLogger<CatalogContentFilter>.Instance);
    }

    private void WriteItems(string json)
    {
        var folder = Path.Combine(CatalogFolder, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Items.json"), json);
    }
}
