using Xunit;

namespace LibreKO.Tests;

public class ZoneCatalogTests
{
    [Theory]
    [InlineData(1, "zone_001")]
    [InlineData(2, "zone_002")]
    [InlineData(11, "zone_011")]
    [InlineData(12, "zone_011")]
    [InlineData(21, "zone_021")]
    [InlineData(30, "zone_030")]
    [InlineData(32, "zone_032")]
    [InlineData(48, "zone_048")]
    [InlineData(61, "zone_061")]
    [InlineData(71, "zone_071")]
    [InlineData(72, "zone_072")]
    [InlineData(73, "zone_073")]
    [InlineData(81, "zone_081")]
    [InlineData(82, "zone_082")]
    public void DesignedZonesUseTheOriginalTerrain(int zoneId, string stem)
    {
        Assert.Equal(stem, ZoneCatalog.Stem(zoneId));
    }

    [Fact]
    public void DisplayNamesStayTheSame()
    {
        Assert.Equal("Moradon", ZoneCatalog.Name(21));
        Assert.Equal("Eslant II", ZoneCatalog.Name(12));
    }
}
