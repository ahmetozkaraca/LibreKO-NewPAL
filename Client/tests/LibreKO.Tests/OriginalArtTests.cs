using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class OriginalArtTests
{
    private const int ListedItem = 120310000;
    private const int UnlistedItem = 120050000;
    private const int WarpIdsPerZone = 100;

    private static readonly string[] CatalogFiles =
        { "Weapons", "Armor", "Shields", "Accessories", "Consumables", "Materials", "QuestItems", "System" };

    private static string RepoRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

    private static string ClientAsset(string resPath) =>
        Path.Combine(RepoRoot(), "Client", resPath["res://".Length..].Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    public void IconIndexMapsItemIdsToFiles()
    {
        var index = OriginalArt.ParseIconIndex("{\"120310000\":\"w_sword_t1.png\",\"bad\":\"x.png\",\"5\":7}");

        Assert.Single(index);
        Assert.Equal("w_sword_t1.png", index[ListedItem]);
    }

    [Fact]
    public void BrokenIconIndexIsEmpty()
    {
        Assert.Empty(OriginalArt.ParseIconIndex("not json"));
    }

    [Fact]
    public void ListedItemUsesOriginalIconAndUnlistedFallsBack()
    {
        var index = new Dictionary<int, string> { [ListedItem] = "w_sword_t1.png" };

        Assert.Equal(OriginalArt.ItemIconRoot + "w_sword_t1.png", OriginalArt.ItemIconPath(index, ListedItem));
        Assert.Null(OriginalArt.ItemIconPath(index, UnlistedItem));
    }

    [Fact]
    public void EveryCatalogItemHasAnOriginalIcon()
    {
        var index = OriginalArt.ParseIconIndex(File.ReadAllText(ClientAsset(OriginalArt.ItemIconIndex)));
        string catalog = Path.Combine(RepoRoot(), "Server", "LibreKO.Game", "Seed", "Catalog", "Items");

        var missing = new List<int>();
        foreach (string name in CatalogFiles)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(catalog, name + ".json")));
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                int id = item.GetProperty("Id").GetInt32();
                if (OriginalArt.ItemIconPath(index, id) is not { } path || !File.Exists(ClientAsset(path)))
                    missing.Add(id);
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void WarpListParsesNamesLevelsAndImagePaths()
    {
        var parsed = WarpData.Parse(
            "{\"2101\":{\"n\":\"Karus Hold\",\"d\":\"Text\",\"img\":\"zone_001_from_moradon\",\"lo\":35,\"hi\":0},\"x\":{}}",
            OriginalArt.WarpRoot);

        var dest = Assert.Single(parsed).Value;
        Assert.Equal("Karus Hold", dest.Name);
        Assert.Equal("Text", dest.Description);
        Assert.Equal(OriginalArt.WarpRoot + "zone_001_from_moradon.png", dest.Image);
        Assert.Equal(35, dest.MinLevel);
        Assert.Equal(0, dest.MaxLevel);
    }

    [Fact]
    public void WarpWithoutImageHasNoImagePath()
    {
        var parsed = WarpData.Parse("{\"7\":{\"n\":\"A\"}}", OriginalArt.WarpRoot);

        Assert.Equal("", parsed[7].Image);
    }

    [Fact]
    public void OriginalWarpListCoversEveryDesignedWarp()
    {
        var parsed = WarpData.Parse(File.ReadAllText(ClientAsset(OriginalArt.WarpRoot + "warps.json")), OriginalArt.WarpRoot);
        using var design = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(RepoRoot(), "Tools", "ContentForge", "zones", "design.json")));

        var expected = new List<int>();
        foreach (var zone in design.RootElement.GetProperty("zones").EnumerateArray())
        {
            int first = zone.GetProperty("ids")[0].GetInt32();
            int index = 0;
            foreach (var gate in zone.GetProperty("gates").EnumerateArray().Where(g => g.GetProperty("kind").GetString() == "warp_list"))
                foreach (var _ in gate.GetProperty("targets").EnumerateArray())
                    expected.Add(first * WarpIdsPerZone + ++index);
        }

        Assert.NotEmpty(expected);
        Assert.Equal(expected.OrderBy(id => id), parsed.Keys.OrderBy(id => id));
        Assert.All(parsed.Values, d => Assert.False(string.IsNullOrWhiteSpace(d.Name)));
    }
}
