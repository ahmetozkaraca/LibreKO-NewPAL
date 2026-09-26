using System.Runtime.CompilerServices;
using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class ZoneMapTests
{
    private const int Verts = 5;
    private const float Cell = 4f;
    private const int Cells = Verts - 1;
    private const ushort PortalEvent = ZoneMap.FirstEventTile;

    [Fact]
    public void AWrittenMapReadsBackEveryPart()
    {
        var heights = Enumerable.Range(0, Verts * Verts).Select(i => (float)i).ToArray();
        var tiles = new ushort[Cells * Cells];
        tiles[1 * Cells + 2] = ZoneMap.TileBlocked;
        tiles[3 * Cells + 0] = PortalEvent;

        var map = ZoneMapFile.Parse(ZoneMapWriter.Write(
            Verts, Cell, heights, tiles,
            [new ObjectEvent { Index = 2101, Type = 5, Belong = 1, ControlNpcId = 1, PosX = 6, PosY = 2, PosZ = 7 }],
            [new WarpInfo { WarpId = 2101, Group = 1, Name = "Karus Hold", Fee = 300, Zone = 1, X = 420, Z = 440, Nation = 1, MinLevel = 35 }],
            [new ZonePortal { Event = PortalEvent, Name = "pass", Zone = 11, X = 140, Z = 512, Nation = 1, MinLevel = 60, MaxLevel = 70 }],
            [new ZoneSafeArea { X = 8, Z = 8, Radius = 3, Nation = 2 }],
            [new ZoneArena { Kind = ArenaZones.MoradonPersonArena, X = 4, Z = 12, Radius = 2, ExitX = 12, ExitZ = 12 }]));

        map.Should().NotBeNull();
        map!.VertsPerSide.Should().Be(Verts);
        map.CellSize.Should().Be(Cell);
        map.Extent.Should().Be(Cells * Cell);
        map.TileAt(2, 1).Should().Be(ZoneMap.TileBlocked);
        map.TileAt(0, 3).Should().Be(PortalEvent);
        map.TileAt(Cells, 0).Should().Be(ZoneMap.OutsideMap);
        map.HeightAt(4f, 0f).Should().Be(1f);
        map.HeightAt(0f, 4f).Should().Be(Verts);

        var gate = map.ObjectEvents[2101];
        (gate.Type, gate.Belong, gate.ControlNpcId, gate.PosX, gate.PosZ, gate.Life).Should().Be(((short)5, 1, (short)1, 6f, 7f, ObjectEvent.Alive));

        var warp = map.Warps[2101];
        (warp.Group, warp.Name, warp.Fee, warp.Zone, warp.X, warp.Z, warp.Nation, warp.MinLevel, warp.MaxLevel)
            .Should().Be(((short)1, "Karus Hold", 300u, (short)1, 420f, 440f, (short)1, (byte)35, byte.MaxValue));

        var portal = map.PortalAt(1f, 13f);
        portal.Should().NotBeNull();
        (portal!.Zone, portal.X, portal.Z, portal.Nation, portal.MinLevel, portal.MaxLevel)
            .Should().Be(((short)11, 140f, 512f, (short)1, (byte)60, (byte)70));
        map.PortalAt(5f, 5f).Should().BeNull();

        map.SafeAreaAt(10f, 8f)!.Nation.Should().Be(2);
        map.SafeAreaAt(12f, 8f).Should().BeNull();
        var arena = map.ArenaAt(5f, 13f);
        arena.Should().NotBeNull();
        (arena!.Kind, arena.ExitX, arena.ExitZ).Should().Be((ArenaZones.MoradonPersonArena, 12f, 12f));
        map.Arena(ArenaZones.MoradonPartyArena).Should().BeNull();
    }

    [Fact]
    public void HeightsFollowTheTerrainMeshTriangles()
    {
        var heights = new float[Verts * Verts];
        heights[1 * Verts + 1] = 8f;

        var map = Flat(heights);

        map.HeightAt(3f, 1f).Should().BeApproximately(0f, 1e-4f, "the lower triangle of cell (0,0) does not reach vertex (1,1)");
        map.HeightAt(3f, 3f).Should().BeApproximately(4f, 1e-4f);
        map.HeightAt(4f, 4f).Should().BeApproximately(8f, 1e-4f);
        map.HeightAt(-0.1f, 2f).Should().BeNull();
        map.HeightAt(2f, Cells * Cell).Should().BeNull();
    }

    [Theory]
    [InlineData(new byte[] { (byte)'N', (byte)'O', (byte)'P', (byte)'E' })]
    [InlineData(new byte[0])]
    public void ANonZoneMapFileIsRejected(byte[] data)
        => ZoneMapFile.Parse(data).Should().BeNull();

    [Fact]
    public void AnotherVersionOrATruncatedFileIsRejected()
    {
        var good = ZoneMapWriter.Write(Verts, Cell, new float[Verts * Verts], new ushort[Cells * Cells]);

        ZoneMapFile.Parse(good).Should().NotBeNull();
        ZoneMapFile.Parse(ZoneMapWriter.Write(Verts, Cell, new float[Verts * Verts], new ushort[Cells * Cells], version: ZoneMapFile.Version + 1))
            .Should().BeNull();
        ZoneMapFile.Parse(good[..^4]).Should().BeNull();
    }

    [Fact]
    public void TheGeneratorOutputLoads()
    {
        var map = ZoneMapFile.Load(FixturePath("zone_900.zmap"));

        map.Should().NotBeNull("Tools/ContentForge/servermap/test_build.py --write-fixture produces it");
        map!.VertsPerSide.Should().Be(17);
        map.HeightAt(20f, 20f).Should().Be(10f);
        map.TileAtPosition(49f, 10f).Should().Be(ZoneMap.TileBlocked);
        map.TileAtPosition(10f, 42f).Should().Be(ZoneMap.TileWalkable);
        map.Warps.Keys.Should().Equal(9001, 9002, 9003);
        var traveller = new UserSession(Substitute.For<IClient>(), characterId: 1, accountId: 1)
        {
            Nation = AccountNation.Karus,
            Level = 5,
        };
        map.Warps[9001].Admit(traveller).Should().Be(ZoneEntryResult.LevelTooLow);
        traveller.Nation = AccountNation.ElMorad;
        map.Warps[9001].Admit(traveller).Should().Be(ZoneEntryResult.NotQualified);
        map.ObjectEvents[9003].ControlNpcId.Should().Be(2);
        map.PortalAt(8f, 56f)!.Zone.Should().Be(92);
        map.SafeAreaAt(20f, 20f)!.Nation.Should().Be(0);
        map.SafeAreaAt(58f, 8f)!.Nation.Should().Be(1);
        map.ArenaAt(40f, 52f)!.Kind.Should().Be(ArenaZones.MoradonPartyArena);
        (map.Arena(ArenaZones.MoradonPartyArena)!.ExitX, map.Arena(ArenaZones.MoradonPartyArena)!.ExitZ).Should().Be((20f, 22f));
        map.ArenaAt(56f, 56f)!.Kind.Should().Be(ArenaZones.MoradonPersonArena);
    }

    [Fact]
    public void MapManagerLoadsEachFileOnceAndShareItBetweenZones()
    {
        var dir = Directory.CreateTempSubdirectory("zmap");
        try
        {
            File.WriteAllBytes(Path.Combine(dir.FullName, "zone_011.zmap"), ZoneMapWriter.Write(
                Verts, Cell, Enumerable.Repeat(3f, Verts * Verts).ToArray(), new ushort[Cells * Cells],
                warps:
                [
                    new WarpInfo { WarpId = 1101, Group = 1, Zone = 1, X = 10, Z = 10 },
                    new WarpInfo { WarpId = 1102, Group = 2, Zone = 2, X = 20, Z = 20 },
                ]));
            var gameData = Substitute.For<IGameDataService>();
            gameData.ZoneInfoTable.Returns(new Dictionary<short, ZoneInfoData>
            {
                [11] = new() { ZoneNo = 11, SmdName = "zone_011.zmap" },
                [12] = new() { ZoneNo = 12, SmdName = "zone_011.zmap" },
                [21] = new() { ZoneNo = 21, SmdName = "karus2004.smd" },
            });
            gameData.GameEventsByZone.Returns(Array.Empty<GameEventData>().ToLookup(ev => ev.ZoneNum));

            var maps = new MapManager(Substitute.For<ILogger<MapManager>>());
            maps.LoadAll(gameData, dir.FullName);

            maps.GetMap(11).Should().BeSameAs(maps.GetMap(12));
            maps.GetHeight(12, 5f, 5f).Should().Be(3f);
            maps.GetWarpList(11, 2).Select(warp => warp.WarpId).Should().Equal((short)1102);
            maps.GetMap(21).Should().BeNull();
            maps.IsValidPosition(21, 9999f, 9999f).Should().BeTrue("a zone without a map is not held to one");
            maps.IsValidPosition(11, Cells * Cell, 1f).Should().BeFalse();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void MapManagerFindsPortalsAndLeavesOtherEventTilesToTheEventTable()
    {
        var tiles = new ushort[Cells * Cells];
        tiles[0] = PortalEvent;
        tiles[1] = PortalEvent + 1;
        tiles[2] = ZoneMap.TileBlocked;
        var maps = new MapManager(Substitute.For<ILogger<MapManager>>());
        maps.Add(1, new ZoneMap(Verts, Cell, new float[Verts * Verts], tiles, [], [], [new ZonePortal { Event = PortalEvent, Zone = 11 }]));

        maps.GetPortal(1, 1f, 1f)!.Zone.Should().Be(11);
        maps.GetPortal(1, 5f, 1f).Should().BeNull();
        maps.IsMovable(1, 9f, 1f).Should().BeFalse();
        maps.IsMovable(1, 13f, 1f).Should().BeTrue();
    }

    private static ZoneMap Flat(float[] heights)
        => new(Verts, Cell, heights, new ushort[Cells * Cells], [], [], []);

    private static string FixturePath(string name, [CallerFilePath] string source = "")
        => Path.Combine(Path.GetDirectoryName(source)!, "Fixtures", name);
}
