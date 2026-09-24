using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.World;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class ContentCatalogTests : IDisposable
{
    private const int Sword = 120010000;
    private const int Shield = 190410000;
    private const int Potion = 389010000;
    private const int MissingItem = 999999000;

    private readonly string _contentRoot = Path.Combine(Path.GetTempPath(), "libreko-catalog-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<int, ItemData> _items = new()
    {
        [Sword] = new ItemData { Num = Sword },
        [Shield] = new ItemData { Num = Shield },
        [Potion] = new ItemData { Num = Potion },
    };

    public void Dispose()
    {
        if (Directory.Exists(_contentRoot))
            Directory.Delete(_contentRoot, recursive: true);
    }

    [Fact]
    public void TheCatalogIsOffByDefault()
    {
        new GameServerSettings().Catalog.Enabled.Should().BeFalse();
    }

    [Fact]
    public void AnOffCatalogKeepsEveryItem()
    {
        var filtered = Filter(enabled: false).FilterItems(_items);

        filtered.Should().BeSameAs(_items);
    }

    [Fact]
    public void AnOnCatalogKeepsOnlyTheItemsItsFilesList()
    {
        WriteItems("Weapons.json", $"[{{ \"Id\": {Sword}, \"Name\": \"Sword\" }}]");
        WriteItems("Consumables.json", $"[{{ \"Id\": {Potion} }}]");

        var filtered = Filter(enabled: true).FilterItems(_items);

        filtered.Keys.Should().BeEquivalentTo([Sword, Potion]);
        filtered[Sword].Should().BeSameAs(_items[Sword]);
    }

    [Fact]
    public void ACatalogItemTheItemTableLacksIsLeftOut()
    {
        WriteItems("Weapons.json", $"[{{ \"Id\": {Sword} }}, {{ \"Id\": {MissingItem} }}]");

        var filtered = Filter(enabled: true).FilterItems(_items);

        filtered.Keys.Should().BeEquivalentTo([Sword]);
    }

    [Fact]
    public void AnItemListedTwiceIsRefused()
    {
        WriteItems("Weapons.json", $"[{{ \"Id\": {Sword} }}]");
        WriteItems("Armor.json", $"[{{ \"Id\": {Sword} }}]");

        var load = () => Filter(enabled: true).FilterItems(_items);

        load.Should().Throw<InvalidOperationException>().WithMessage($"*{Sword}*");
    }

    [Fact]
    public void AnEmptyCatalogIsRefusedRatherThanRemovingEveryItem()
    {
        WriteItems("Weapons.json", "[]");

        var load = () => Filter(enabled: true).FilterItems(_items);

        load.Should().Throw<InvalidOperationException>().WithMessage("*lists no items*");
    }

    [Fact]
    public void AnOnCatalogWithoutItsFolderIsRefused()
    {
        var load = () => Filter(enabled: true).FilterItems(_items);

        load.Should().Throw<InvalidOperationException>().WithMessage("*does not exist*");
    }

    [Fact]
    public void AnInvalidFileIsRefusedByName()
    {
        WriteItems("Broken.json", "[{ \"Id\": ");

        var load = () => Filter(enabled: true).FilterItems(_items);

        load.Should().Throw<InvalidOperationException>().WithMessage("*Broken.json*");
    }

    [Fact]
    public void AWeaponStyleIsReadFromTheCatalog()
    {
        WriteItems("Weapons.json",
            $"[{{ \"Id\": {Sword}, \"Style\": \"WarriorDefence\" }}, {{ \"Id\": {Shield} }}]");
        var filter = Filter(enabled: true);

        filter.FilterItems(_items);

        filter.Current.Should().NotBeNull();
        filter.Current!.StyleOf(Sword).Should().Be(WeaponStyle.WarriorDefence);
        filter.Current.StyleOf(Shield).Should().Be(WeaponStyle.None);
    }

    [Fact]
    public void AnUnknownWeaponStyleIsRefused()
    {
        WriteItems("Weapons.json", $"[{{ \"Id\": {Sword}, \"Style\": \"Pikeman\" }}]");

        var load = () => Filter(enabled: true).FilterItems(_items);

        load.Should().Throw<InvalidOperationException>().WithMessage("*Weapons.json*");
    }

    [Fact]
    public void AnOffCatalogPublishesNoCatalog()
    {
        var filter = Filter(enabled: false);

        filter.FilterItems(_items);

        filter.Current.Should().BeNull();
    }

    private CatalogContentFilter Filter(bool enabled)
    {
        var settings = new GameServerSettings();
        settings.Catalog.Enabled = enabled;
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(_contentRoot);
        return new CatalogContentFilter(
            Options.Create(settings), environment, NullLogger<CatalogContentFilter>.Instance);
    }

    private void WriteItems(string fileName, string json)
    {
        var folder = Path.Combine(_contentRoot, ContentCatalogSettings.DefaultDirectory, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, fileName), json);
    }
}
