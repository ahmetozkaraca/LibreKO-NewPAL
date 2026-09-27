"""Moradon's street plan in zone metres (x east, z north): walls, gates, streets, the square and building lots.

The plan is geometry only. `compose.py` turns each lot into kit pieces and `build.py` writes the layout file
that the terrain generator reads (`moradon_layout.json`).
"""
import math
import random
from dataclasses import dataclass, field

CENTER = (512.0, 512.0)
WALL_X = (392.0, 632.0)
WALL_Z = (412.0, 612.0)
CHAMFER = 24.0
WALL_THICK = 3.2
WALL_HEIGHT = 8.0
RING_LANE = 6.0
GROUND_Y = 30.0
GROUND_SLOPE = (-0.010, -0.005)
SEED = 21

GATES = {
    "north": {"at": (512.0, 612.0), "out": (0.0, 1.0)},
    "south": {"at": (512.0, 412.0), "out": (0.0, -1.0)},
    "west": {"at": (392.0, 512.0), "out": (-1.0, 0.0)},
    "east": {"at": (632.0, 512.0), "out": (1.0, 0.0)},
}
GATE_WIDTH = 14.0

SQUARE = (486.0, 538.0, 490.0, 534.0)
STREETS = [
    ("main_south", "cobble", (506.0, 518.0, 412.0, 490.0)),
    ("main_north", "cobble", (507.0, 517.0, 534.0, 612.0)),
    ("west_street", "cobble", (392.0, 486.0, 507.0, 517.0)),
    ("east_street", "cobble", (538.0, 632.0, 506.0, 518.0)),
    ("lane_w", "dirt", (449.0, 455.0, 420.0, 604.0)),
    ("lane_e", "dirt", (575.0, 581.0, 420.0, 604.0)),
    ("lane_s", "dirt", (400.0, 624.0, 455.0, 461.0)),
    ("lane_n", "dirt", (400.0, 624.0, 567.0, 573.0)),
]


def ground_y(x, z):
    """City ground: a plane rising gently to the south-west, away from the river."""
    return GROUND_Y + GROUND_SLOPE[0] * (x - CENTER[0]) + GROUND_SLOPE[1] * (z - CENTER[1])


def wall_polygon():
    x0, x1 = WALL_X
    z0, z1 = WALL_Z
    c = CHAMFER
    return [(x0 + c, z0), (x1 - c, z0), (x1, z0 + c), (x1, z1 - c), (x1 - c, z1), (x0 + c, z1), (x0, z1 - c),
            (x0, z0 + c)]


def rect_poly(r):
    x0, x1, z0, z1 = r
    return [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]


def inside_wall(x, z, margin=0.0):
    x0, x1 = WALL_X
    z0, z1 = WALL_Z
    if not (x0 + margin <= x <= x1 - margin and z0 + margin <= z <= z1 - margin):
        return False
    lim = x1 - x0 + z1 - z0
    for sx, sz in ((x0, z0), (x1, z0), (x1, z1), (x0, z1)):
        d = abs(x - sx) + abs(z - sz)
        if d < CHAMFER + margin * math.sqrt(2) and d < lim:
            return False
    return True


@dataclass
class Lot:
    """A building lot: centre, frontage (along the street), depth, and the zone direction its front faces."""
    kind: str
    x: float
    z: float
    front: float
    depth: float
    facing: tuple
    name: str = ""
    extra: dict = field(default_factory=dict)

    def corners(self):
        fx, fz = self.facing
        rx, rz = fz, -fx
        hw, hd = self.front / 2, self.depth / 2
        return [(self.x + rx * sx * hw + fx * sz * hd, self.z + rz * sx * hw + fz * sz * hd)
                for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]

    def aabb(self):
        pts = self.corners()
        xs, zs = [p[0] for p in pts], [p[1] for p in pts]
        return min(xs), max(xs), min(zs), max(zs)

    def door(self, out=1.2):
        fx, fz = self.facing
        return (self.x + fx * (self.depth / 2 + out), self.z + fz * (self.depth / 2 + out))


EAST, WEST, NORTH, SOUTH = (1.0, 0.0), (-1.0, 0.0), (0.0, 1.0), (0.0, -1.0)

SPECIAL = [
    Lot("town_hall", 528.0, 543.0, 22.0, 14.0, SOUTH, "town_hall"),
    Lot("chapel", 494.0, 550.0, 13.0, 26.0, SOUTH, "chapel"),
    Lot("inn", 495.0, 483.0, 14.0, 12.0, NORTH, "inn"),
    Lot("guild_hall", 556.0, 499.0, 14.0, 12.0, NORTH, "guild_hall"),
    Lot("shop", 500.0, 426.0, 10.0, 10.0, EAST, "armourer", {"trade": "armour"}),
    Lot("shop", 500.0, 438.0, 10.0, 10.0, EAST, "alchemist", {"trade": "potions"}),
    Lot("shop", 501.0, 450.0, 8.0, 8.0, EAST, "general_goods", {"trade": "goods"}),
    Lot("smithy", 525.0, 428.0, 12.0, 12.0, WEST, "blacksmith"),
    Lot("shop", 524.0, 441.0, 10.0, 10.0, WEST, "weaponsmith", {"trade": "weapons"}),
    Lot("shop", 523.0, 451.0, 8.0, 8.0, WEST, "tailor", {"trade": "cloth"}),
    Lot("stable", 556.0, 432.0, 8.0, 14.0, WEST, "stable"),
]


def overlaps(a, b, gap=0.05):
    ax0, ax1, az0, az1 = a
    bx0, bx1, bz0, bz1 = b
    return ax0 < bx1 - gap and bx0 < ax1 - gap and az0 < bz1 - gap and bz0 < az1 - gap


def open_areas():
    return [SQUARE] + [r for _, _, r in STREETS]


def blocks():
    """Rectangles between the ring lane, the streets, the lanes and the square."""
    xa, xb = WALL_X[0] + WALL_THICK / 2 + RING_LANE, WALL_X[1] - WALL_THICK / 2 - RING_LANE
    za, zb = WALL_Z[0] + WALL_THICK / 2 + RING_LANE, WALL_Z[1] - WALL_THICK / 2 - RING_LANE
    sx0, sx1, sz0, sz1 = SQUARE
    return [
        (xa, 449.0, za, 455.0), (455.0, 506.0, za, 455.0), (518.0, 575.0, za, 455.0), (581.0, xb, za, 455.0),
        (xa, 449.0, 461.0, 507.0), (455.0, 506.0, 461.0, sz0), (455.0, sx0, sz0, 507.0),
        (518.0, 575.0, 461.0, sz0), (sx1, 575.0, sz0, 506.0), (581.0, xb, 461.0, 506.0),
        (xa, 449.0, 517.0, 567.0), (455.0, sx0, 517.0, sz1), (455.0, 507.0, sz1, 567.0),
        (517.0, 575.0, sz1, 567.0), (sx1, 575.0, 518.0, sz1), (581.0, xb, 518.0, 567.0),
        (xa, 449.0, 573.0, zb), (455.0, 507.0, 573.0, zb), (517.0, 575.0, 573.0, zb), (581.0, xb, 573.0, zb),
    ]


def lot_fits(lot, taken):
    box = lot.aabb()
    if any(overlaps(box, o) for o in open_areas()):
        return False
    if any(overlaps(box, t.aabb(), gap=-0.01) for t in taken):
        return False
    return all(inside_wall(x, z, WALL_THICK / 2 + RING_LANE - 0.01) for x, z in lot.corners())


def fill_block(block, taken, rng):
    x0, x1, z0, z1 = block
    edges = [
        (SOUTH, (x0, z0), (1.0, 0.0), x1 - x0),
        (EAST, (x1, z0), (0.0, 1.0), z1 - z0),
        (NORTH, (x1, z1), (-1.0, 0.0), x1 - x0),
        (WEST, (x0, z1), (0.0, -1.0), z1 - z0),
    ]
    depth_room = {SOUTH: z1 - z0, NORTH: z1 - z0, EAST: x1 - x0, WEST: x1 - x0}
    for facing, (sx, sz), (dx, dz), length in edges:
        s = 0.0
        max_depth = max(6.0, min(12.0, depth_room[facing] / 2 - 2.0))
        while s < length - 5.9:
            wanted = rng.choice([6.0, 6.0, 8.0, 8.0, 10.0, 12.0])
            placed = False
            for width in [w for w in (12.0, 10.0, 8.0, 6.0) if w <= min(wanted, length - s)]:
                depth = rng.choice([d for d in (8.0, 10.0, 12.0) if d <= max_depth] or [6.0])
                if width >= 10.0 and depth > 8.0:
                    depth = 8.0
                cx = sx + dx * (s + width / 2) - facing[0] * depth / 2
                cz = sz + dz * (s + width / 2) - facing[1] * depth / 2
                lot = Lot("house", cx, cz, width, depth, facing)
                if lot_fits(lot, taken):
                    taken.append(lot)
                    s += width
                    placed = True
                    break
            if not placed:
                s += 1.0
            elif rng.random() < 0.08:
                s += 2.0


def lots():
    rng = random.Random(SEED)
    taken = [Lot(l.kind, l.x, l.z, l.front, l.depth, l.facing, l.name, dict(l.extra)) for l in SPECIAL]
    for b in blocks():
        fill_block(b, taken, rng)
    return taken
