"""Build the server zone maps (`Server/LibreKO.Game/Map/<stem>.zmap`) from our terrain and design.json.

Reads, per zone of `Tools/ContentForge/zones/design.json`, the client heightmap
`Client/assets/terrain/<stem>/heightmap.png` and, when present, `collision.bin`. Zones whose heightmap
is missing are skipped. The file format is documented in `README.md` next to this script.
"""

from __future__ import annotations

import argparse
import json
import math
import struct
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image

REPO = Path(__file__).resolve().parents[3]
DEFAULT_DESIGN = REPO / "Tools" / "ContentForge" / "zones" / "design.json"
DEFAULT_TERRAIN = REPO / "Client" / "assets" / "terrain"
DEFAULT_OUT = REPO / "Server" / "LibreKO.Game" / "Map"

MAGIC = b"ZMAP"
VERSION = 1
CELL_M = 4.0
TERRAIN3D_DESCRIPTOR = "terrain3d.json"
COLLISION_MAGIC = b"KOCL"

TILE_WALKABLE = 0
TILE_BLOCKED = 1
FIRST_EVENT_TILE = 2

OBJECT_WARP_GATE = 5
NATION_ALL = 0
MIN_LEVEL_NONE = 0
MAX_LEVEL_NONE = 255
DEFAULT_WARP_FEE = 0
NO_INSTANCE = 0
WARP_ARRIVAL_RADIUS_M = 0.0
WARP_ID_STRIDE = 100

MAX_WALKABLE_SLOPE_DEG = 40.0
DEEP_WATER_M = 1.2
WALL_NORMAL_Y = 0.5
WALL_MIN_HEIGHT_M = 1.0
ROOF_CLEARANCE_M = 4.0
PORTAL_RADIUS_M = 6.0

ARENA_PARTY = 1
ARENA_PERSONAL = 2
ARENA_EXIT_MARGIN_M = 4.0

SETTLEMENT_KINDS = ("castle_town", "town", "castle")


class DesignError(Exception):
    pass


@dataclass
class ZoneEntries:
    objects: list
    warps: list
    portals: list
    safe_areas: list
    arenas: list


def load_design(path: Path) -> dict:
    with path.open(encoding="utf-8") as f:
        return json.load(f)


def load_heightmap(path: Path) -> np.ndarray:
    with Image.open(path) as img:
        if img.mode != "RGBA" or img.width != img.height:
            raise DesignError(f"{path}: expected a square RGBA8 PNG, got {img.mode} {img.width}x{img.height}")
        n = img.width
        data = img.tobytes()
    return np.frombuffer(data, dtype="<f4").reshape(n, n).astype(np.float32)


def load_collision(path: Path) -> np.ndarray | None:
    if not path.exists():
        return None
    buf = path.read_bytes()
    if len(buf) < 8 or buf[:4] != COLLISION_MAGIC:
        raise DesignError(f"{path}: not a KOCL collision file")
    (count,) = struct.unpack_from("<I", buf, 4)
    need = 8 + count * 9 * 4
    if len(buf) < need:
        raise DesignError(f"{path}: truncated, {count} triangles need {need} bytes")
    return np.frombuffer(buf, dtype="<f4", count=count * 9, offset=8).reshape(count, 3, 3).astype(np.float64)


def cell_size(folder: Path) -> float:
    """Metres per heightmap cell: the Terrain3D descriptor's cellSize when the zone has one, else 4."""
    path = folder / TERRAIN3D_DESCRIPTOR
    if not path.exists():
        return CELL_M
    cell = float(json.loads(path.read_text(encoding="utf-8"))["cellSize"])
    if cell <= 0:
        raise DesignError(f"{path}: cellSize must be positive")
    return cell


def height_at(heights: np.ndarray, x: float, z: float, cell: float = CELL_M) -> float:
    n = heights.shape[0]
    cells = n - 1
    gx, gz = x / cell, z / cell
    cx = min(max(int(math.floor(gx)), 0), cells - 1)
    cz = min(max(int(math.floor(gz)), 0), cells - 1)
    fx, fz = gx - cx, gz - cz
    h00 = float(heights[cz, cx])
    h10 = float(heights[cz, cx + 1])
    h01 = float(heights[cz + 1, cx])
    h11 = float(heights[cz + 1, cx + 1])
    if fx + fz <= 1.0:
        return h00 + (h10 - h00) * fx + (h01 - h00) * fz
    return h11 + (h01 - h11) * (1.0 - fx) + (h10 - h11) * (1.0 - fz)


def zones_by_id(design: dict) -> dict[int, dict]:
    index = {}
    for zone in design["zones"]:
        for zone_id in zone["ids"]:
            if zone_id in index:
                raise DesignError(f"zone id {zone_id} is listed twice")
            index[zone_id] = zone
    return index


def nation_id(design: dict, name: str | None) -> int:
    if name is None:
        return NATION_ALL
    try:
        return int(design["nations"][name])
    except KeyError as exc:
        raise DesignError(f"unknown nation '{name}'") from exc


def title(name: str) -> str:
    return " ".join(part.capitalize() for part in name.split("_"))


def destination_name(target: dict, dest: dict) -> str:
    if "name" in target:
        return target["name"]
    if "name" in dest:
        return dest["name"]
    features = dest.get("features", [])
    arrival = target.get("arrival", "default")
    for feature in features:
        if feature.get("name") == arrival:
            return title(arrival)
    for kind in SETTLEMENT_KINDS:
        for feature in features:
            if feature.get("kind") == kind:
                return title(feature["name"])
    return f"Zone {dest['ids'][0]}"


def arrival_point(dest: dict, target: dict) -> tuple[float, float]:
    arrival = target.get("arrival", "default")
    try:
        x, z = dest["arrivals"][arrival]
    except KeyError as exc:
        raise DesignError(f"zone {dest['stem']} has no arrival '{arrival}'") from exc
    return float(x), float(z)


def arena_exit(zone: dict, feature: dict) -> tuple[float, float]:
    cx, cz = (float(v) for v in feature["center"])
    radius = float(feature["radiusM"])
    if "exit" in feature:
        return tuple(float(v) for v in feature["exit"])
    for x, z in zone.get("respawn", {}).values():
        if math.hypot(x - cx, z - cz) > radius:
            return float(x), float(z)
    return cx, max(cz - radius - ARENA_EXIT_MARGIN_M, 0.0)


def build_arenas(zone: dict) -> list:
    arenas = []
    for feature in zone.get("features", []):
        if feature.get("kind") != "arena":
            continue
        ex, ez = arena_exit(zone, feature)
        arenas.append({
            "kind": ARENA_PARTY if feature.get("party") else ARENA_PERSONAL,
            "x": float(feature["center"][0]),
            "z": float(feature["center"][1]),
            "radius": float(feature["radiusM"]),
            "exitX": ex,
            "exitZ": ez,
            "name": feature["name"],
        })
    return arenas


def build_safe_areas(design: dict, zone: dict) -> list:
    return [
        {
            "x": float(area["center"][0]),
            "z": float(area["center"][1]),
            "radius": float(area["radiusM"]),
            "nation": nation_id(design, area.get("nation")),
        }
        for area in zone.get("safeAreas", [])
    ]


def build_entries(design: dict) -> dict[str, ZoneEntries]:
    by_id = zones_by_id(design)
    result = {}
    for zone in design["zones"]:
        first_id = zone["ids"][0]
        objects, warps, portals = [], [], []
        warp_index = 0
        gate_ordinal = 0
        for gate in zone.get("gates", []):
            kind = gate["kind"]
            gx, gz = (float(v) for v in gate["at"])
            if kind == "warp_list":
                gate_ordinal += 1
                gate_warps = []
                for target in gate["targets"]:
                    warp_index += 1
                    dest = by_id.get(target["zone"])
                    if dest is None:
                        raise DesignError(f"{zone['stem']}: gate {gate['name']} targets unknown zone {target['zone']}")
                    ax, az = arrival_point(dest, target)
                    gate_warps.append({
                        "warpId": first_id * WARP_ID_STRIDE + warp_index,
                        "group": gate_ordinal,
                        "name": destination_name(target, dest),
                        "announce": "",
                        "fee": int(target.get("fee", DEFAULT_WARP_FEE)),
                        "zone": int(target["zone"]),
                        "x": ax,
                        "z": az,
                        "radius": WARP_ARRIVAL_RADIUS_M,
                        "nation": nation_id(design, target.get("nation")),
                        "minLevel": int(target.get("minLevel", MIN_LEVEL_NONE)),
                        "maxLevel": int(target.get("maxLevel", MAX_LEVEL_NONE)),
                        "instanceSet": int(target.get("instanceSet", NO_INSTANCE)),
                    })
                if not gate_warps:
                    raise DesignError(f"{zone['stem']}: warp gate {gate['name']} has no targets")
                nations = {warp["nation"] for warp in gate_warps}
                objects.append({
                    "index": gate_warps[0]["warpId"],
                    "type": OBJECT_WARP_GATE,
                    "belong": nations.pop() if len(nations) == 1 else NATION_ALL,
                    "controlNpcId": gate_ordinal,
                    "status": 0,
                    "posX": gx,
                    "posY": 0.0,
                    "posZ": gz,
                    "name": gate["name"],
                })
                warps.extend(gate_warps)
            elif kind == "portal":
                if len(gate["targets"]) != 1:
                    raise DesignError(f"{zone['stem']}: portal {gate['name']} needs exactly one target")
                target = gate["targets"][0]
                dest = by_id.get(target["zone"])
                if dest is None:
                    raise DesignError(f"{zone['stem']}: portal {gate['name']} targets unknown zone {target['zone']}")
                ax, az = arrival_point(dest, target)
                portals.append({
                    "event": FIRST_EVENT_TILE + len(portals),
                    "name": gate["name"],
                    "zone": int(target["zone"]),
                    "x": ax,
                    "z": az,
                    "nation": nation_id(design, target.get("nation")),
                    "minLevel": int(target.get("minLevel", MIN_LEVEL_NONE)),
                    "maxLevel": int(target.get("maxLevel", MAX_LEVEL_NONE)),
                    "at": [gx, gz],
                    "radius": PORTAL_RADIUS_M,
                })
            else:
                raise DesignError(f"{zone['stem']}: gate {gate['name']} has unknown kind '{kind}'")
        result[zone["stem"]] = ZoneEntries(objects, warps, portals, build_safe_areas(design, zone), build_arenas(zone))
    return result


def slope_blocked(heights: np.ndarray, cell: float) -> np.ndarray:
    h00 = heights[:-1, :-1]
    h10 = heights[:-1, 1:]
    h01 = heights[1:, :-1]
    h11 = heights[1:, 1:]
    rise = np.maximum.reduce([
        np.abs(h10 - h00), np.abs(h01 - h00), np.abs(h11 - h10), np.abs(h11 - h01),
    ])
    return rise / cell > math.tan(math.radians(MAX_WALKABLE_SLOPE_DEG))


def mark(mask: np.ndarray, x: float, z: float, cell: float) -> None:
    cells = mask.shape[0]
    cx, cz = int(math.floor(x / cell)), int(math.floor(z / cell))
    if 0 <= cx < cells and 0 <= cz < cells:
        mask[cz, cx] = True


def collision_masks(heights: np.ndarray, tris: np.ndarray | None, water_level: float | None, cell: float):
    """Cells behind walls, cells under decks over water (bridges) and cells under roofs: flat faces over dry
    ground well above all of it, the tops of building and wall boxes."""
    cells = heights.shape[0] - 1
    walls = np.zeros((cells, cells), dtype=bool)
    decks = np.zeros((cells, cells), dtype=bool)
    if tris is None or len(tris) == 0:
        return walls, decks
    normals = np.cross(tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0])
    lengths = np.linalg.norm(normals, axis=1)
    valid = lengths > 0
    flat = valid & (np.abs(normals[:, 1]) >= WALL_NORMAL_Y * lengths)
    steep = valid & ~flat
    step = cell / 2
    extent = (cells - 1e-3) * cell
    for tri in tris[steep]:
        cx = float(tri[:, 0].mean())
        cz = float(tri[:, 2].mean())
        ground = height_at(heights, min(max(cx, 0.0), extent), min(max(cz, 0.0), extent), cell)
        if float(tri[:, 1].max()) < ground + WALL_MIN_HEIGHT_M:
            continue
        for a, b in ((0, 1), (1, 2), (2, 0)):
            ax, az, bx, bz = tri[a, 0], tri[a, 2], tri[b, 0], tri[b, 2]
            samples = int(math.ceil(math.hypot(bx - ax, bz - az) / step)) + 1
            for t in np.linspace(0.0, 1.0, samples):
                mark(walls, ax + (bx - ax) * t, az + (bz - az) * t, cell)
    for tri in tris[flat]:
        x0 = max(int(math.floor(tri[:, 0].min() / cell)), 0)
        x1 = min(int(math.floor(tri[:, 0].max() / cell)), cells - 1)
        z0 = max(int(math.floor(tri[:, 2].min() / cell)), 0)
        z1 = min(int(math.floor(tri[:, 2].max() / cell)), cells - 1)
        if x0 > x1 or z0 > z1:
            continue
        top = float(tri[:, 1].min())
        under = heights[z0:z1 + 2, x0:x1 + 2]
        if water_level is not None and top > water_level and float(under.min()) < water_level:
            decks[z0:z1 + 1, x0:x1 + 1] = True
        elif top > float(under.max()) + ROOF_CLEARANCE_M:
            walls[z0:z1 + 1, x0:x1 + 1] |= cells_in_triangle(tri, x0, x1, z0, z1, cell)
    return walls, decks


def cells_in_triangle(tri: np.ndarray, x0: int, x1: int, z0: int, z1: int, cell: float) -> np.ndarray:
    xs = (np.arange(x0, x1 + 1) + 0.5) * cell
    zs = (np.arange(z0, z1 + 1) + 0.5) * cell
    px, pz = np.meshgrid(xs, zs)
    (ax, az), (bx, bz), (cx, cz) = tri[0, [0, 2]], tri[1, [0, 2]], tri[2, [0, 2]]
    d1 = (px - bx) * (az - bz) - (ax - bx) * (pz - bz)
    d2 = (px - cx) * (bz - cz) - (bx - cx) * (pz - cz)
    d3 = (px - ax) * (cz - az) - (cx - ax) * (pz - az)
    neg = (d1 < 0) | (d2 < 0) | (d3 < 0)
    pos = (d1 > 0) | (d2 > 0) | (d3 > 0)
    return ~(neg & pos)


def design_points(zone: dict):
    for name, point in zone.get("arrivals", {}).items():
        yield f"arrival {name}", point
    for key in ("start", "respawn"):
        for name, point in zone.get(key, {}).items():
            yield f"{key} {name}", point
    for name, point in zone.get("npcSpots", {}).items():
        yield f"npc {name}", point
    for gate in zone.get("gates", []):
        if gate["kind"] == "warp_list":
            yield f"gate {gate['name']}", gate["at"]
    for area in zone.get("safeAreas", []):
        yield "safe area", area["center"]
    for arena in build_arenas(zone):
        yield f"arena exit {arena['name']}", (arena["exitX"], arena["exitZ"])


def build_tiles(zone: dict, heights: np.ndarray, tris: np.ndarray | None, portals: list, warn,
                cell: float = CELL_M) -> np.ndarray:
    cells = heights.shape[0] - 1
    water = zone.get("water", {}).get("level")
    blocked = slope_blocked(heights, cell)
    walls, decks = collision_masks(heights, tris, water, cell)
    if water is not None:
        corners_top = np.maximum.reduce([heights[:-1, :-1], heights[:-1, 1:], heights[1:, :-1], heights[1:, 1:]])
        blocked |= (corners_top < water - DEEP_WATER_M) & ~decks
    blocked |= walls

    for label, (x, z) in design_points(zone):
        cx, cz = int(math.floor(x / cell)), int(math.floor(z / cell))
        if not (0 <= cx < cells and 0 <= cz < cells):
            raise DesignError(f"{zone['stem']}: {label} at ({x}, {z}) is outside the map")
        if blocked[cz, cx]:
            warn(f"{zone['stem']}: {label} at ({x}, {z}) is on a blocked cell; keeping it walkable")
            blocked[cz, cx] = False

    tiles = np.where(blocked, TILE_BLOCKED, TILE_WALKABLE).astype("<u2")
    centers = (np.arange(cells, dtype=np.float64) + 0.5) * cell
    cz_grid, cx_grid = np.meshgrid(centers, centers, indexing="ij")
    for portal in portals:
        px, pz = portal["at"]
        inside = (cx_grid - px) ** 2 + (cz_grid - pz) ** 2 <= PORTAL_RADIUS_M ** 2
        if not inside.any():
            mark_cell = np.zeros_like(inside)
            mark(mark_cell, px, pz, cell)
            inside = mark_cell
        tiles[inside] = portal["event"]
    return tiles


def encode(heights: np.ndarray, tiles: np.ndarray, zone: dict, entries: ZoneEntries, cell: float = CELL_M) -> bytes:
    n = heights.shape[0]
    for obj in entries.objects:
        obj["posY"] = round(height_at(heights, obj["posX"], obj["posZ"], cell), 3)
    doc = {
        "stem": zone["stem"],
        "zoneIds": zone["ids"],
        "objects": entries.objects,
        "warps": entries.warps,
        "portals": entries.portals,
        "safeAreas": entries.safe_areas,
        "arenas": entries.arenas,
    }
    body = json.dumps(doc, separators=(",", ":"), ensure_ascii=True).encode("utf-8")
    return b"".join([
        MAGIC,
        struct.pack("<IIf", VERSION, n, cell),
        heights.astype("<f4").tobytes(),
        tiles.astype("<u2").tobytes(),
        struct.pack("<I", len(body)),
        body,
    ])


def build_zone(zone: dict, entries: ZoneEntries, terrain_root: Path, warn) -> bytes | None:
    folder = terrain_root / zone["stem"]
    heightmap = folder / "heightmap.png"
    if not heightmap.exists():
        return None
    heights = load_heightmap(heightmap)
    cell = cell_size(folder)
    expected = int(round(zone["sizeM"] / cell)) + 1
    if heights.shape[0] != expected:
        raise DesignError(f"{heightmap}: {heights.shape[0]}x{heights.shape[0]} but sizeM {zone['sizeM']} at {cell} m "
                          f"cells needs {expected}")
    tris = load_collision(folder / "collision.bin")
    tiles = build_tiles(zone, heights, tris, entries.portals, warn, cell)
    return encode(heights, tiles, zone, entries, cell)


def build(design_path: Path, terrain_root: Path, out_dir: Path, only: set[str] | None = None, log=print) -> dict[str, str]:
    design = load_design(design_path)
    entries = build_entries(design)
    status = {}
    for zone in design["zones"]:
        stem = zone["stem"]
        if only and stem not in only:
            continue
        data = build_zone(zone, entries[stem], terrain_root, lambda msg: log(f"warning: {msg}"))
        if data is None:
            log(f"skip {stem}: {terrain_root / stem / 'heightmap.png'} not found (build the terrain first)")
            status[stem] = "skipped"
            continue
        out_dir.mkdir(parents=True, exist_ok=True)
        target = out_dir / f"{stem}.zmap"
        target.write_bytes(data)
        log(f"wrote {target} ({len(data)} bytes, {len(entries[stem].warps)} warps, {len(entries[stem].portals)} portals)")
        status[stem] = "built"
    return status


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--design", type=Path, default=DEFAULT_DESIGN)
    parser.add_argument("--terrain-root", type=Path, default=DEFAULT_TERRAIN)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--zones", nargs="*", help="only these stems")
    args = parser.parse_args(argv)
    try:
        build(args.design, args.terrain_root, args.out, set(args.zones) if args.zones else None)
    except DesignError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
