using System.Collections.Generic;
using Xunit;

namespace LibreKO.Tests;

public class ItemSearchTests
{
    private const int CatalogSword = 120010000, RetailSword = 120050000;

    [Fact]
    public void WithoutAServerListEveryItemIsListed()
    {
        Assert.True(ItemSearch.IsListed(RetailSword, null));
    }

    [Fact]
    public void AServerListHidesItemsOutsideIt()
    {
        var listed = new HashSet<int> { CatalogSword };

        Assert.True(ItemSearch.IsListed(CatalogSword, listed));
        Assert.False(ItemSearch.IsListed(RetailSword, listed));
    }
}
