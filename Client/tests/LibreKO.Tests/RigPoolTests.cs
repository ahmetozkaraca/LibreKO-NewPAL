using System.Collections.Generic;
using System.Linq;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class RigPoolTests
{
    private sealed class Tree(string name, params Tree[] kids)
    {
        public string Name { get; } = name;
        public List<Tree> Kids { get; } = kids.ToList();
    }

    private static int Count(Tree t) => t.Kids.Count;

    private static Tree At(Tree t, int i) => t.Kids[i];

    [Fact]
    public void CollectListsEveryDescendantButTheRoot()
    {
        var root = new Tree("rig", new Tree("skeleton", new Tree("flinch")), new Tree("body"));
        var all = new HashSet<Tree>();

        RigPool.Collect(root, Count, At, all);

        Assert.Equal(new[] { "body", "flinch", "skeleton" }, all.Select(t => t.Name).OrderBy(n => n));
    }

    [Fact]
    public void StraysAreTheTopmostNodesAddedAfterTheRigWasBuilt()
    {
        var skeleton = new Tree("skeleton", new Tree("flinch"));
        var part = new Tree("part");
        var root = new Tree("rig", skeleton, part);
        var originals = new HashSet<Tree>();
        RigPool.Collect(root, Count, At, originals);

        var weapon = new Tree("weapon", new Tree("glow"));
        skeleton.Kids.Add(weapon);
        var aura = new Tree("aura");
        part.Kids.Add(aura);
        var strays = new List<Tree>();

        RigPool.Strays(root, originals, Count, At, strays);

        Assert.Equal(new[] { weapon, aura }, strays);
    }

    [Fact]
    public void AnUntouchedRigHasNoStrays()
    {
        var root = new Tree("rig", new Tree("skeleton", new Tree("flinch")));
        var originals = new HashSet<Tree>();
        RigPool.Collect(root, Count, At, originals);
        var strays = new List<Tree>();

        RigPool.Strays(root, originals, Count, At, strays);

        Assert.Empty(strays);
    }
}
