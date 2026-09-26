using Xunit;

namespace LibreKO.Tests;

public class OriginalModelsTests
{
    [Fact]
    public void ModelsResolveUnderTheOriginalObjectsFolder()
    {
        Assert.Equal("res://assets/original/objects/cf_tree_oak_a.glb", OriginalModels.PathOf("cf_tree_oak_a"));
    }
}
