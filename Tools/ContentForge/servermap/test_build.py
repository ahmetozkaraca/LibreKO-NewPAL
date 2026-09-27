"""Tests for build.py against synthetic terrain. Run: python Tools/ContentForge/servermap/test_build.py

`--write-fixture` rewrites the server test fixture `Server/tests/LibreKO.Game.Tests/Fixtures/zone_900.zmap`.
"""

from __future__ import annotations

import json
import math
import struct
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build  # noqa: E402

FIXTURE = build.REPO / "Server" / "tests" / "LibreKO.Game.Tests" / "Fixtures" / "zone_900.zmap"

SIZE_M = 64
VERTS = SIZE_M // 4 + 1
BASE_HEIGHT = 10.0
CLIFF_HEIGHT = 40.0
CLIFF_FROM_COLUMN = 13
TRENCH_ROWS = range(10, 13)
TRENCH_COLUMNS = range(0, 6)
WATER_LEVEL = 5.0
DECK_HEIGHT = 6.0


def write_heightmap(path: Path, heights: np.ndarray) -> None:
    n = heights.shape[0]
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.frombytes("RGBA", (n, n), heights.astype("<f4").tobytes()).save(path)


def write_collision(path: Path, triangles: list[list[tuple[float, float, float]]]) -> None:
    flat = [c for tri in triangles for vertex in tri for c in vertex]
    path.write_bytes(build.COLLISION_MAGIC + struct.pack("<I", len(triangles)) + struct.pack(f"<{len(flat)}f", *flat))


def synthetic_heights() -> np.ndarray:
    heights = np.full((VERTS, VERTS), BASE_HEIGHT, dtype=np.float32)
    heights[:, CLIFF_FROM_COLUMN:] = CLIFF_HEIGHT
    for row in TRENCH_ROWS:
        for column in TRENCH_COLUMNS:
            heights[row, column] = 0.0
    return heights


def synthetic_design() -> dict:
    return {
        "version": 1,
        "nations": {"karus": 1, "elmorad": 2},
        "zones": [
            {
                "ids": [90, 91],
                "stem": "zone_900",
                "sizeM": SIZE_M,
                "water": {"level": WATER_LEVEL},
                "features": [
                    {"kind": "town", "name": "test_town", "center": [20, 20], "radiusM": 10},
                    {"kind": "arena", "name": "pit", "center": [40, 52], "radiusM": 6, "party": True},
                    {"kind": "arena", "name": "ring", "center": [56, 56], "radiusM": 4},
                ],
                "npcSpots": {"gatekeeper": [50, 30]},
                "arrivals": {"default": [20, 20], "from_south": [30, 20]},
                "respawn": {"karus": [20, 22]},
                "safeAreas": [{"center": [20, 20], "radiusM": 12}, {"center": [58, 8], "radiusM": 4, "nation": "karus"}],
                "gates": [
                    {"name": "stone", "at": [32, 32], "kind": "warp_list", "targets": [
                        {"zone": 92, "arrival": "default", "minLevel": 10, "nation": "karus"},
                        {"zone": 90, "arrival": "from_south", "fee": 300},
                    ]},
                    {"name": "pass", "at": [8, 56], "kind": "portal", "targets": [
                        {"zone": 92, "arrival": "default", "minLevel": 20, "maxLevel": 40, "nation": "elmorad"},
                    ]},
                    {"name": "back_stone", "at": [20, 40], "kind": "warp_list", "targets": [
                        {"zone": 92, "arrival": "default", "name": "Far Field"},
                    ]},
                ],
            },
            {
                "ids": [92],
                "stem": "zone_901",
                "sizeM": SIZE_M,
                "features": [],
                "arrivals": {"default": [12, 12]},
                "gates": [{"name": "home", "at": [12, 16], "kind": "warp_list", "targets": [{"zone": 90}]}],
            },
        ],
    }


def synthetic_collision() -> list[list[tuple[float, float, float]]]:
    wall = [(26.0, BASE_HEIGHT, 20.0), (26.0, BASE_HEIGHT, 30.0), (26.0, BASE_HEIGHT + 4.0, 25.0)]
    deck_a = [(8.0, DECK_HEIGHT, 40.0), (12.0, DECK_HEIGHT, 40.0), (8.0, DECK_HEIGHT, 47.0)]
    deck_b = [(12.0, DECK_HEIGHT, 40.0), (12.0, DECK_HEIGHT, 47.0), (8.0, DECK_HEIGHT, 47.0)]
    return [wall, deck_a, deck_b]


def make_workspace(root: Path) -> tuple[Path, Path]:
    root.mkdir(parents=True, exist_ok=True)
    design_path = root / "design.json"
    design_path.write_text(json.dumps(synthetic_design()), encoding="utf-8")
    terrain = root / "terrain"
    write_heightmap(terrain / "zone_900" / "heightmap.png", synthetic_heights())
    write_collision(terrain / "zone_900" / "collision.bin", synthetic_collision())
    return design_path, terrain


def build_fixture(root: Path) -> bytes:
    design_path, terrain = make_workspace(root)
    out = root / "out"
    build.build(design_path, terrain, out, log=lambda _: None)
    return (out / "zone_900.zmap").read_bytes()


def parse(data: bytes):
    assert data[:4] == build.MAGIC
    version, n, cell = struct.unpack_from("<IIf", data, 4)
    offset = 16
    heights = np.frombuffer(data, dtype="<f4", count=n * n, offset=offset).reshape(n, n)
    offset += n * n * 4
    tiles = np.frombuffer(data, dtype="<u2", count=(n - 1) ** 2, offset=offset).reshape(n - 1, n - 1)
    offset += (n - 1) ** 2 * 2
    (length,) = struct.unpack_from("<I", data, offset)
    doc = json.loads(data[offset + 4:offset + 4 + length])
    assert offset + 4 + length == len(data)
    return version, n, cell, heights, tiles, doc


def cell(x: float, z: float) -> tuple[int, int]:
    return int(z // build.CELL_M), int(x // build.CELL_M)


class BuildTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.root = Path(self._tmp.name)

    def tearDown(self):
        self._tmp.cleanup()

    def built(self):
        return parse(build_fixture(self.root))

    def test_header_and_heights_round_trip(self):
        version, n, cell_size, heights, tiles, doc = self.built()
        self.assertEqual((version, n, cell_size), (build.VERSION, VERTS, build.CELL_M))
        np.testing.assert_array_equal(heights, synthetic_heights())
        self.assertEqual(tiles.shape, (VERTS - 1, VERTS - 1))
        self.assertEqual(doc["zoneIds"], [90, 91])

    def test_warp_ids_follow_the_first_zone_id_and_gate_order(self):
        *_, doc = self.built()
        warps = doc["warps"]
        self.assertEqual([w["warpId"] for w in warps], [9001, 9002, 9003])
        self.assertEqual([w["group"] for w in warps], [1, 1, 2])
        self.assertEqual((warps[0]["zone"], warps[0]["x"], warps[0]["z"]), (92, 12.0, 12.0))
        self.assertEqual((warps[0]["nation"], warps[0]["minLevel"], warps[0]["maxLevel"]), (1, 10, build.MAX_LEVEL_NONE))
        self.assertEqual((warps[1]["zone"], warps[1]["x"], warps[1]["fee"]), (90, 30.0, 300))
        self.assertEqual(warps[1]["name"], "Test Town")
        self.assertEqual(warps[2]["name"], "Far Field")
        gates = doc["objects"]
        self.assertEqual([(g["index"], g["type"], g["controlNpcId"]) for g in gates], [(9001, 5, 1), (9003, 5, 2)])
        self.assertEqual(gates[0]["posY"], BASE_HEIGHT)

    def test_real_design_warp_ids(self):
        entries = build.build_entries(build.load_design(build.DEFAULT_DESIGN))
        self.assertEqual([w["warpId"] for w in entries["zone_021"].warps], list(range(2101, 2110)))
        self.assertEqual(
            [(w["warpId"], w["zone"], w["instanceSet"]) for w in entries["zone_030"].warps if w["instanceSet"]],
            [(3003, 81, 1), (3004, 81, 2), (3005, 82, 1), (3006, 82, 2)])
        self.assertEqual([(w["warpId"], w["group"]) for w in entries["zone_011"].warps], [(1101, 1), (1102, 2)])
        self.assertEqual([(p["event"], p["zone"], p["nation"]) for p in entries["zone_001"].portals], [(2, 11, 1)])

    def test_portal_cells_carry_the_portal_event(self):
        *_, tiles, doc = self.built()
        portal = doc["portals"][0]
        self.assertEqual((portal["event"], portal["zone"], portal["nation"]), (build.FIRST_EVENT_TILE, 92, 2))
        self.assertEqual((portal["minLevel"], portal["maxLevel"], portal["x"], portal["z"]), (20, 40, 12.0, 12.0))
        self.assertEqual(tiles[cell(8, 56)], build.FIRST_EVENT_TILE)
        self.assertEqual(tiles[cell(8, 40 - 12)], build.TILE_WALKABLE)

    def test_cliffs_deep_water_and_walls_block_and_decks_do_not(self):
        *_, tiles, _ = self.built()
        self.assertEqual(tiles[cell(49, 10)], build.TILE_BLOCKED, "cliff")
        self.assertEqual(tiles[cell(2, 42)], build.TILE_BLOCKED, "deep water")
        self.assertEqual(tiles[cell(10, 42)], build.TILE_WALKABLE, "bridge deck over water")
        self.assertEqual(tiles[cell(26, 25)], build.TILE_BLOCKED, "wall")
        self.assertEqual(tiles[cell(20, 20)], build.TILE_WALKABLE)

    def test_roofs_over_dry_ground_block_the_cells_under_them(self):
        design_path, terrain = make_workspace(self.root)
        top = BASE_HEIGHT + 8.0
        roof = [[(36.0, top, 44.0), (44.0, top, 44.0), (44.0, top, 52.0)],
                [(36.0, top, 44.0), (44.0, top, 52.0), (36.0, top, 52.0)]]
        write_collision(terrain / "zone_900" / "collision.bin", synthetic_collision() + roof)
        build.build(design_path, terrain, self.root / "out", log=lambda _: None)
        *_, tiles, _ = parse((self.root / "out" / "zone_900.zmap").read_bytes())
        self.assertEqual(tiles[cell(40, 48)], build.TILE_BLOCKED, "under a roof")
        self.assertEqual(tiles[cell(10, 42)], build.TILE_WALKABLE, "bridge deck over water")
        self.assertEqual(tiles[cell(28, 48)], build.TILE_WALKABLE)

    def test_cell_size_comes_from_the_terrain3d_descriptor(self):
        design_path, terrain = make_workspace(self.root)
        fine = 2.0
        n = int(SIZE_M / fine) + 1
        heights = np.full((n, n), BASE_HEIGHT, dtype=np.float32)
        heights[:, n - 4:] = CLIFF_HEIGHT
        write_heightmap(terrain / "zone_900" / "heightmap.png", heights)
        (terrain / "zone_900" / build.TERRAIN3D_DESCRIPTOR).write_text(json.dumps({"cellSize": fine}), encoding="utf-8")
        build.build(design_path, terrain, self.root / "out", log=lambda _: None)
        _, verts, cell_size, _, tiles, doc = parse((self.root / "out" / "zone_900.zmap").read_bytes())
        self.assertEqual((verts, cell_size), (n, fine))
        self.assertEqual(tiles.shape, (n - 1, n - 1))
        self.assertEqual(tiles[int(20 // fine), n - 5], build.TILE_BLOCKED, "cliff at 2 m cells")
        self.assertEqual(tiles[int(20 // fine), int(20 // fine)], build.TILE_WALKABLE)
        stone = next(o for o in doc["objects"] if o["name"] == "stone")
        self.assertEqual(stone["posY"], BASE_HEIGHT)

    def test_design_points_stay_walkable(self):
        *_, tiles, _ = self.built()
        self.assertEqual(tiles[cell(50, 30)], build.TILE_WALKABLE)

    def test_safe_areas_and_arenas(self):
        *_, doc = self.built()
        self.assertEqual(doc["safeAreas"], [
            {"x": 20.0, "z": 20.0, "radius": 12.0, "nation": 0},
            {"x": 58.0, "z": 8.0, "radius": 4.0, "nation": 1},
        ])
        pit, ring = doc["arenas"]
        self.assertEqual((pit["kind"], pit["x"], pit["z"], pit["radius"]), (build.ARENA_PARTY, 40.0, 52.0, 6.0))
        self.assertEqual((pit["exitX"], pit["exitZ"]), (20.0, 22.0), "the first respawn point outside the ring")
        self.assertEqual(ring["kind"], build.ARENA_PERSONAL)

    def test_real_design_arena_ring(self):
        entries = build.build_entries(build.load_design(build.DEFAULT_DESIGN))
        (arena,) = entries["zone_048"].arenas
        self.assertEqual((arena["kind"], arena["x"], arena["z"], arena["radius"]), (build.ARENA_PERSONAL, 128.0, 128.0, 60.0))
        self.assertGreater(math.hypot(arena["exitX"] - 128.0, arena["exitZ"] - 128.0), arena["radius"])

    def test_missing_heightmap_is_skipped(self):
        design_path, terrain = make_workspace(self.root)
        lines = []
        status = build.build(design_path, terrain, self.root / "out", log=lines.append)
        self.assertEqual(status, {"zone_900": "built", "zone_901": "skipped"})
        self.assertTrue(any("skip zone_901" in line for line in lines))
        self.assertFalse((self.root / "out" / "zone_901.zmap").exists())

    def test_heightmap_size_must_match_the_design(self):
        design_path, terrain = make_workspace(self.root)
        write_heightmap(terrain / "zone_900" / "heightmap.png", np.zeros((VERTS + 4, VERTS + 4), dtype=np.float32))
        with self.assertRaises(build.DesignError):
            build.build(design_path, terrain, self.root / "out", log=lambda _: None)

    def test_output_is_deterministic_and_the_server_fixture_is_current(self):
        first = build_fixture(self.root / "a")
        second = build_fixture(self.root / "b")
        self.assertEqual(first, second)
        self.assertEqual(FIXTURE.read_bytes(), first, "rerun test_build.py --write-fixture")


def write_fixture() -> None:
    with tempfile.TemporaryDirectory() as tmp:
        data = build_fixture(Path(tmp))
    FIXTURE.parent.mkdir(parents=True, exist_ok=True)
    FIXTURE.write_bytes(data)
    print(f"wrote {FIXTURE} ({len(data)} bytes)")


if __name__ == "__main__":
    if "--write-fixture" in sys.argv:
        write_fixture()
    else:
        unittest.main()
