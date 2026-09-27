using FluentAssertions;
using LibreKO.Game.World;

namespace LibreKO.Game.Tests;

public class NpcPathfinderTests
{
    private const int Cells = 128;
    private const float FineCell = 1f;
    private const int WallX = 60;
    private const int WallFromZ = 30;
    private const int WallToZ = 70;

    private static ZoneMap WalledMap(float cell)
    {
        var tiles = new ushort[Cells * Cells];
        for (int z = WallFromZ; z <= WallToZ; z++)
            tiles[z * Cells + WallX] = ZoneMap.TileBlocked;
        return new ZoneMap(Cells + 1, cell, new float[(Cells + 1) * (Cells + 1)], tiles, [], [], []);
    }

    [Fact]
    public void TheSearchCoversTheSameGroundAtFinerCells()
    {
        NpcPathfinder.SearchBudget(4f).Should().Be(256);
        NpcPathfinder.SearchBudget(8f).Should().Be(256);
        NpcPathfinder.SearchBudget(2f).Should().Be(1024);
        NpcPathfinder.SearchBudget(1f).Should().Be(4096);
    }

    [Fact]
    public void AWallAtOneMetreCellsIsWalkedAround()
    {
        var map = WalledMap(FineCell);

        var step = NpcPathfinder.FindNextStep(map, 50.5f, 50.5f, 70.5f, 50.5f);

        step.Should().NotBeNull();
        var (x, z) = step!.Value;
        map.TileAtPosition(x, z).Should().Be(ZoneMap.TileWalkable);
        MathF.Abs(z - 50.5f).Should().BeGreaterThan(0.5f, "the first step turns toward an end of the wall");
    }
}
