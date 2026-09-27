"""City walls, towers and gatehouses of Moradon from village-kit masonry pieces.

Curtain walls are two faces of `Stairs_Exterior_SingleSideThick` blocks (2 x 1 x 0.4 m, scaled x2 and
stretched to fit each run) with a paved walk and merlons on top; towers and gatehouses are stone blocks of
the kit's walls scaled up, with `Roof_Tower_RoundTiles` spires and a stone arch over each gate passage.
"""
import math

from . import plan
from .compose import STOREY, STRUCTURE, Building, Block, to_zone

V = "village/"
WALL_BLOCK = V + "Stairs_Exterior_SingleSideThick"
WALL_SCALE = 2.0
WALL_BLOCK_LEN = 2.0 * WALL_SCALE
WALL_BLOCK_H = 1.0 * WALL_SCALE
WALL_BLOCK_T = 0.4 * WALL_SCALE
WALL_LAYERS = 4
WALL_FOOTING = 1
WALK = V + "Floor_Brick"
WALK_TILE = 2.0
TOWER_SCALE = 1.5
TOWER_MODULES = 2
TOWER_STOREYS = 3
TOWER_ROOF = "Roof_Tower_RoundTiles"
TOWER_HALF = TOWER_MODULES * 2.0 * TOWER_SCALE / 2
GATE_SCALE = 2.0
GATE_ARCH = "DoorFrame_Round_Brick"
GATE_ARCH_SCALE = 2.5
GATE_PASSAGE = 4.0
GATE_HALF_LEN = 6.0
GATE_HALF_DEPTH = 4.0
MID_TOWERS = {"north": (464.0, 560.0), "south": (464.0, 560.0), "west": (474.0, 550.0), "east": (474.0, 550.0)}
FOOT = 1.5


def zone_yaw_face(fx, fz):
    """Zone yaw that turns a piece's front (+z) toward zone direction (fx, fz)."""
    return math.atan2(fx, fz)


def box_poly(cx, cz, ux, uz, hl, hw):
    nx, nz = uz, -ux
    return [[round(cx + ux * sl * hl + nx * sw * hw, 3), round(cz + uz * sl * hl + nz * sw * hw, 3)]
            for sl, sw in ((-1, -1), (1, -1), (1, 1), (-1, 1))]


def edges():
    pts = plan.wall_polygon()
    return [(pts[i], pts[(i + 1) % len(pts)]) for i in range(len(pts))]


def tower_points():
    pts = list(plan.wall_polygon())
    x0, x1 = plan.WALL_X
    z0, z1 = plan.WALL_Z
    pts += [(x, z1) for x in MID_TOWERS["north"]] + [(x, z0) for x in MID_TOWERS["south"]]
    pts += [(x0, z) for z in MID_TOWERS["west"]] + [(x1, z) for z in MID_TOWERS["east"]]
    for g in plan.GATES.values():
        gx, gz = g["at"]
        ax, az = g["out"][1], -g["out"][0]
        off = GATE_HALF_LEN + TOWER_HALF
        pts += [(gx + ax * off, gz + az * off), (gx - ax * off, gz - az * off)]
    return pts


def wall_runs():
    """Curtain wall centre-line runs between towers and gatehouses."""
    stops = [(p, TOWER_HALF) for p in tower_points()] + [(g["at"], GATE_HALF_LEN) for g in plan.GATES.values()]
    runs = []
    for (ax, az), (bx, bz) in edges():
        length = math.hypot(bx - ax, bz - az)
        ux, uz = (bx - ax) / length, (bz - az) / length
        cuts = []
        for (px, pz), half in stops:
            t = (px - ax) * ux + (pz - az) * uz
            if abs((px - ax) * uz - (pz - az) * ux) < 0.5 and -0.5 <= t <= length + 0.5:
                cuts.append((t - half, t + half))
        cuts.sort()
        s = 0.0
        for c0, c1 in cuts:
            if c0 > s + 1.0:
                runs.append(((ax + ux * s, az + uz * s), (ax + ux * c0, az + uz * c0)))
            s = max(s, c1)
        if s < length - 1.0:
            runs.append(((ax + ux * s, az + uz * s), (bx, bz)))
    return runs


def outward(cx, cz, nx, nz):
    return (nx, nz) if not plan.inside_wall(cx + nx * 5, cz + nz * 5) else (-nx, -nz)


def curtain(items, boxes, a, b):
    ax, az = a
    bx, bz = b
    length = math.hypot(bx - ax, bz - az)
    ux, uz = (bx - ax) / length, (bz - az) / length
    cx, cz = (ax + bx) / 2, (az + bz) / 2
    nx, nz = outward(cx, cz, uz, -ux)
    n = max(1, int(round(length / WALL_BLOCK_LEN)))
    stretch = length / (n * WALL_BLOCK_LEN)
    half = plan.WALL_THICK / 2
    base = min(plan.ground_y(ax, az), plan.ground_y(bx, bz)) - WALL_FOOTING * WALL_BLOCK_H
    top = base + (WALL_LAYERS + WALL_FOOTING) * WALL_BLOCK_H
    yaw = zone_yaw_face(ux, uz)
    scale = [WALL_SCALE, WALL_SCALE, WALL_SCALE * stretch]
    for i in range(n):
        t = (i + 0.5) * WALL_BLOCK_LEN * stretch
        px, pz = ax + ux * t, az + uz * t
        for layer in range(WALL_LAYERS + WALL_FOOTING):
            y = base + layer * WALL_BLOCK_H
            for side in (1.0, -1.0):
                off = side * (half - WALL_BLOCK_T / 2)
                items.append([WALL_BLOCK, px + nx * off, y, pz + nz * off, yaw, scale, STRUCTURE])
        mx, mz = px + nx * (half - 0.2) - ux * WALL_BLOCK_LEN * stretch / 4, pz + nz * (half - 0.2) - uz * WALL_BLOCK_LEN * stretch / 4
        items.append([WALL_BLOCK, mx, top, mz, yaw, [1.0, 1.2, stretch], STRUCTURE])
    tiles = max(1, int(round(length / WALK_TILE)))
    walk_w = (plan.WALL_THICK - 2 * WALL_BLOCK_T) / WALK_TILE + 0.02
    for i in range(tiles):
        t = (i + 0.5) * length / tiles
        items.append([WALK, ax + ux * t, top - 0.08, az + uz * t, yaw,
                      [walk_w, 1.0, length / tiles / WALK_TILE], STRUCTURE])
    boxes.append({"polygon": box_poly(cx, cz, ux, uz, length / 2, half), "y0": round(base, 3),
                  "y1": round(top + 1.2, 3), "kind": "wall"})


def scaled(b, s):
    for p in b.pieces:
        p.x, p.y, p.z = p.x * s, p.y * s, p.z * s
        p.scale = [c * s for c in p.scale]


def tower(rng, items, boxes, x, z, facing):
    b = Building("tower")
    blk = Block(b, rng, 0.0, 0.0, 4, 4, TOWER_STOREYS, "stone", "stone")
    for face in range(4):
        for storey in range(TOWER_STOREYS):
            window = storey > 0 and rng.random() < 0.6
            blk.set_slots(face, storey, ["Wall_UnevenBrick_Window_Thin_Round" if window else "wall", "wall"])
    blk.build_walls()
    blk.put(TOWER_ROOF, 0.0, TOWER_STOREYS * STOREY, 0.0)
    scaled(b, TOWER_SCALE)
    base = plan.ground_y(x, z) - FOOT
    for it in to_zone(b, (x, z), facing):
        it[2] += base
        it[6] |= STRUCTURE
        items.append(it)
    boxes.append({"polygon": box_poly(x, z, facing[1], -facing[0], TOWER_HALF, TOWER_HALF), "y0": round(base, 3),
                  "y1": round(base + TOWER_STOREYS * STOREY * TOWER_SCALE, 3), "kind": "tower"})


def gatehouse(rng, items, boxes, g):
    gx, gz = g["at"]
    ox, oz = g["out"]
    along = (oz, -ox)
    b = Building("gatehouse")
    blk = Block(b, rng, 0.0, 0.0, 4, 6, 2, "stone", "stone")
    for face in (1, 3):
        blk.set_slots(face, 0, ["wall", "none", "wall"])
        blk.set_slots(face, 1, ["Wall_UnevenBrick_Window_Thin_Round", "Wall_UnevenBrick_Window_Wide_Round",
                                "Wall_UnevenBrick_Window_Thin_Round"])
    for face in (0, 2):
        blk.set_slots(face, 0, ["wall", "wall"])
        blk.set_slots(face, 1, ["wall", "wall"])
    blk.build_walls()
    blk.put("Roof_RoundTiles_4x6", 0.0, 2 * STOREY, 0.0)
    blk.put("Roof_Front_Brick4", 0.0, 2 * STOREY, 3.0, 0.0)
    blk.put("Roof_Front_Brick4", 0.0, 2 * STOREY, -3.0, math.pi)
    for sx in (-1.0, 1.0):
        blk.put("Wall_UnevenBrick_Straight", sx, 0.0, 1.0, math.pi)
        blk.put("Wall_UnevenBrick_Straight", sx, 0.0, -1.0, 0.0)
        blk.put("Floor_WoodDark", sx, STOREY - 0.02, 0.0)
    for sx, yaw in ((2.0, math.pi / 2), (-2.0, -math.pi / 2)):
        blk.put(GATE_ARCH, sx, 0.0, 0.0, yaw, scale=GATE_ARCH_SCALE / GATE_SCALE)
    scaled(b, GATE_SCALE)
    base = plan.ground_y(gx, gz) - 0.02
    for it in to_zone(b, (gx, gz), along):
        it[2] += base
        it[6] |= STRUCTURE
        items.append(it)
    side_len = (GATE_HALF_LEN - GATE_PASSAGE / 2) / 2
    for sgn in (-1.0, 1.0):
        off = GATE_PASSAGE / 2 + side_len
        boxes.append({"polygon": box_poly(gx + along[0] * sgn * off, gz + along[1] * sgn * off, along[0], along[1],
                                          side_len, GATE_HALF_DEPTH), "y0": round(base - 1.0, 3),
                      "y1": round(base + 2 * STOREY * GATE_SCALE, 3), "kind": "gatehouse"})


def tower_facing(x, z):
    dx, dz = x - plan.CENTER[0], z - plan.CENTER[1]
    if abs(dx) >= abs(dz):
        return (1.0, 0.0) if dx > 0 else (-1.0, 0.0)
    return (0.0, 1.0) if dz > 0 else (0.0, -1.0)


def build(rng):
    items, boxes = [], []
    for a, b in wall_runs():
        curtain(items, boxes, a, b)
    for x, z in tower_points():
        tower(rng, items, boxes, x, z, tower_facing(x, z))
    for g in plan.GATES.values():
        gatehouse(rng, items, boxes, g)
    return items, boxes
