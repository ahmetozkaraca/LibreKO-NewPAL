"""Buildings assembled from Medieval Village MegaKit pieces on the kit's grid.

Building-local frame (the kit's own convention): x to the right when looking at the front, y up, z out of
the front; the footprint is centred on the origin and the ground floor sits at y = 0. A piece yaw is a
rotation about +y in that frame (right-handed, so yaw pi/2 turns the piece's front (+z) toward +x).
Walls are 2 m modules, storeys 3 m.
"""
import math
from dataclasses import dataclass, field

from . import kit

MODULE = 2.0
STOREY = 3.0
GROUNDED = 1
STRUCTURE = 2
V = "village/"
P = "props/"

FRONT, RIGHT, BACK, LEFT = 0, 1, 2, 3
FACE_YAW = {FRONT: 0.0, RIGHT: math.pi / 2, BACK: math.pi, LEFT: -math.pi / 2}
ROOF_LENGTHS = {4: (4, 6, 8), 6: (6, 8, 10, 12, 14), 8: (8, 10, 12, 14)}
GABLE = {4: "Roof_Front_Brick4", 6: "Roof_Front_Brick6", 8: "Roof_Front_Brick8"}

WALLS = {
    "stone": {"wall": ["Wall_UnevenBrick_Straight"],
              "window": ["Wall_UnevenBrick_Window_Wide_Round", "Wall_UnevenBrick_Window_Wide_Flat",
                         "Wall_UnevenBrick_Window_Thin_Round"],
              "door": ["Wall_UnevenBrick_Door_Round", "Wall_UnevenBrick_Door_Flat"],
              "corner": "Corner_Exterior_Brick"},
    "plaster_base": {"wall": ["Wall_Plaster_Straight_Base"],
                     "window": ["Wall_Plaster_Window_Wide_Round", "Wall_Plaster_Window_Wide_Flat",
                                "Wall_Plaster_Window_Thin_Round"],
                     "door": ["Wall_Plaster_Door_Round", "Wall_Plaster_Door_Flat"],
                     "corner": "Corner_Exterior_Wood"},
    "plaster": {"wall": ["Wall_Plaster_Straight", "Wall_Plaster_Straight_L", "Wall_Plaster_Straight_R",
                         "Wall_Plaster_WoodGrid"],
                "window": ["Wall_Plaster_Window_Wide_Round", "Wall_Plaster_Window_Wide_Flat",
                           "Wall_Plaster_Window_Wide_Flat2", "Wall_Plaster_Window_Thin_Round"],
                "door": ["Wall_Plaster_Door_Round", "Wall_Plaster_Door_Flat"],
                "corner": "Corner_Exterior_Wood"},
}
WINDOW_INSERT = {
    "Window_Wide_Round": ("Window_Wide_Round1", ["WindowShutters_Wide_Round_Open", "WindowShutters_Wide_Round_Closed"]),
    "Window_Wide_Flat": ("Window_Wide_Flat1", ["WindowShutters_Wide_Flat_Open", "WindowShutters_Wide_Flat_Closed"]),
    "Window_Wide_Flat2": ("Window_Wide_Flat1", ["WindowShutters_Wide_Flat_Open", "WindowShutters_Wide_Flat_Closed"]),
    "Window_Thin_Round": ("Window_Thin_Round1", ["WindowShutters_Thin_Round_Open", "WindowShutters_Thin_Round_Closed"]),
}
DOORS = {"Round": ["Door_2_Round", "Door_4_Round", "Door_8_Round", "Door_1_Round"],
         "Flat": ["Door_2_Flat", "Door_4_Flat", "Door_8_Flat", "Door_1_Flat"]}
CORNERS = [((-1, 1), 0.0), ((1, 1), math.pi / 2), ((1, -1), math.pi), ((-1, -1), -math.pi / 2)]
VINES = ["Prop_Vine1", "Prop_Vine2", "Prop_Vine4", "Prop_Vine5"]
BRACE_SCALE = 0.55
BRACE_TOP = 2.92
CHIMNEY_SINK = 1.0
DORMER_DEPTH = 1.9
AWNING_Y = 2.0
DOOR_HINGE_X = -0.53
DOOR_DEPTH_Z = -0.1


@dataclass
class Piece:
    key: str
    x: float
    y: float
    z: float
    yaw: float = 0.0
    scale: list = field(default_factory=lambda: [1.0, 1.0, 1.0])
    flags: int = 0


@dataclass
class Box:
    """Collision box in building-local metres: centre (x, z), half sizes, yaw, y range."""
    x: float
    z: float
    hx: float
    hz: float
    y0: float
    y1: float
    yaw: float = 0.0


@dataclass
class Building:
    kind: str
    pieces: list = field(default_factory=list)
    boxes: list = field(default_factory=list)
    footprint: tuple = (0.0, 0.0)
    doors: list = field(default_factory=list)
    lights: list = field(default_factory=list)
    height: float = 0.0
    palette: dict = field(default_factory=dict)
    lift: float = 0.0

    def add(self, key, x, y, z, yaw=0.0, scale=1.0, flags=0):
        sc = [float(scale)] * 3 if isinstance(scale, (int, float)) else [float(c) for c in scale]
        self.pieces.append(Piece(key, float(x), float(y), float(z), float(yaw), sc, flags))


def rot(yaw, x, z):
    c, s = math.cos(yaw), math.sin(yaw)
    return x * c + z * s, -x * s + z * c


class Block:
    """A rectangular body with a gabled roof: span along x (4, 6 or 8 m), ridge along z."""

    def __init__(self, b, rng, cx, cz, span, length, storeys, ground, upper, yaw=0.0, base_y=0.0):
        self.b, self.rng = b, rng
        self.cx, self.cz, self.yaw = cx, cz, yaw
        self.span, self.length, self.storeys = span, length, storeys
        self.ground, self.upper = ground, upper
        self.base_y = base_y
        self.slots = {}
        self.skip_faces = set()

    def put(self, key, lx, y, lz, yaw=0.0, **kw):
        x, z = rot(self.yaw, lx, lz)
        full = V + key if "/" not in key else key
        if self.b.palette:
            full = kit.variant_key(full, self.b.palette.values())
        self.b.add(full, self.cx + x, self.base_y + y, self.cz + z, self.yaw + yaw, **kw)

    def face_frame(self, face):
        s2, l2 = self.span / 2, self.length / 2
        if face == FRONT:
            return (-s2, l2), (1.0, 0.0), self.span
        if face == BACK:
            return (s2, -l2), (-1.0, 0.0), self.span
        if face == RIGHT:
            return (s2, l2), (0.0, -1.0), self.length
        return (-s2, -l2), (0.0, 1.0), self.length

    def modules(self, face):
        return int(round(self.face_frame(face)[2] / MODULE))

    def set_slots(self, face, storey, kinds):
        self.slots[(face, storey)] = kinds

    def material(self, storey):
        return self.ground if storey == 0 else self.upper

    def build_walls(self, first=0):
        for storey in range(first, self.storeys):
            mat = WALLS[self.material(storey)]
            y = storey * STOREY
            for face in (FRONT, RIGHT, BACK, LEFT):
                if face in self.skip_faces:
                    continue
                (sx, sz), (dx, dz), _ = self.face_frame(face)
                n = self.modules(face)
                kinds = self.slots.get((face, storey)) or self.default_slots(face, storey, n)
                for i, kind in enumerate(kinds):
                    px, pz = sx + dx * (MODULE * i + 1), sz + dz * (MODULE * i + 1)
                    self.wall(mat, kind, px, y, pz, FACE_YAW[face], face, storey)
            for (cx, cz), yaw in CORNERS:
                self.put(mat["corner"], cx * self.span / 2, y, cz * self.length / 2, yaw)

    def default_slots(self, face, storey, n):
        out = []
        for i in range(n):
            out.append("window" if self.rng.random() < (0.45 if storey == 0 else 0.6) else "wall")
        return out

    def wall(self, mat, kind, x, y, z, yaw, face, storey):
        if kind == "none":
            return
        if kind in ("door", "balcony_door"):
            key = self.rng.choice(mat["door"])
            self.put(key, x, y, z, yaw)
            style = "Round" if "Round" in key else "Flat"
            door = self.rng.choice(DOORS[style][:3] if kind == "door" else DOORS[style][3:])
            dx, dz = rot(yaw, DOOR_HINGE_X, DOOR_DEPTH_Z)
            self.put(door, x + dx, y, z + dz, yaw)
            if kind == "door":
                ox, oz = rot(yaw, 0.0, 0.8)
                wx, wz = rot(self.yaw, x + ox, z + oz)
                self.b.doors.append((self.cx + wx, self.cz + wz, self.yaw + yaw))
            return
        key = self.rng.choice(mat[kind]) if kind in ("window", "wall") else kind
        self.put(key, x, y, z, yaw)
        for suffix, (insert, shutters) in WINDOW_INSERT.items():
            if key.endswith(suffix):
                self.put(insert, x, y, z, yaw)
                if self.rng.random() < 0.55:
                    self.put(self.rng.choice(shutters), x, y, z, yaw)
                break

    def build_roof(self):
        top = self.storeys * STOREY
        roof = f"Roof_RoundTiles_{int(self.span)}x{int(self.length)}"
        self.put(roof, 0.0, top, 0.0)
        gable = GABLE[self.span]
        self.put(gable, 0.0, top, self.length / 2, 0.0)
        self.put(gable, 0.0, top, -self.length / 2, math.pi)

    def module_point(self, face, i, out=0.0):
        (sx, sz), (dx, dz), _ = self.face_frame(face)
        nx, nz = rot(FACE_YAW[face], 0.0, 1.0)
        return sx + dx * (MODULE * i + 1) + nx * out, sz + dz * (MODULE * i + 1) + nz * out, FACE_YAW[face]

    def roof_height(self, x):
        """Height of the roof's top surface above the wall top at local x (across the span)."""
        lo, hi = kit.bounds(V + f"Roof_RoundTiles_{int(self.span)}x{int(self.length)}")
        slope = (hi[1] - lo[1]) / hi[0]
        return hi[1] - slope * abs(x)

    def balcony(self, face, storey, modules, style="Cross"):
        y = storey * STOREY
        rail = f"Balcony_{style}_Straight"
        for i in modules:
            x, z, yaw = self.module_point(face, i)
            self.put(rail, x, y, z, yaw)
            self.put("Floor_WoodDark_Half3", x, y + 0.01, z, yaw + math.pi)
        edge = [min(modules), max(modules) + 1]
        for i in edge:
            x, z, yaw = self.module_point(face, i - 0.5)
            self.put("Prop_Support", x, y - BRACE_TOP * BRACE_SCALE, z, yaw, scale=BRACE_SCALE)

    def chimney(self, side, along, key="Prop_Chimney"):
        x = side * self.span / 4
        y = self.storeys * STOREY + self.roof_height(x) - CHIMNEY_SINK
        self.put(key, x, y, along)

    def dormers(self, side, positions):
        top = self.storeys * STOREY
        for z in positions:
            x = side * (self.span / 2 - DORMER_DEPTH)
            self.put("Roof_Dormer_RoundTile", x, top - 0.05, z, 0.0 if side > 0 else math.pi)

    def vine(self, face, storey, i):
        x, z, yaw = self.module_point(face, i, out=0.1)
        self.put(self.rng.choice(VINES), x + self.rng.uniform(-0.4, 0.4), (storey + 1) * STOREY - 0.1, z, yaw)

    def awning(self, face, modules, height=AWNING_Y):
        for i in modules:
            x, z, yaw = self.module_point(face, i)
            self.put("Roof_Wooden_2x1", x, height, z, yaw)

    def collider(self):
        x, z = rot(self.yaw, 0.0, 0.0)
        self.b.boxes.append(Box(self.cx + x, self.cz + z, self.span / 2, self.length / 2, self.base_y,
                                self.base_y + self.storeys * STOREY, self.yaw))

    def build(self):
        self.build_walls()
        self.build_roof()
        self.collider()
        return self


PALETTE_WEIGHTS = {
    "roof": [(None, 50), ("brown", 22), ("amber", 15), ("slate", 13)],
    "plaster": [(None, 35), ("cream", 30), ("ochre", 15), ("rose", 20)],
    "wood": [(None, 60), ("dark", 40)],
    "stone": [(None, 70), ("sand", 30)],
}


def pick_palette(rng, **fixed):
    out = {}
    for part, options in PALETTE_WEIGHTS.items():
        if part in fixed:
            out[part] = fixed[part]
            continue
        total = sum(w for _, w in options)
        r = rng.uniform(0, total)
        for token, w in options:
            r -= w
            if r <= 0:
                out[part] = token
                break
    return out


def test_house(rng):
    b = Building("test")
    blk = Block(b, rng, 0.0, 0.0, 6, 8, 2, "stone", "plaster")
    blk.set_slots(FRONT, 0, ["window", "door", "window"])
    blk.build()
    b.footprint = (6.0, 8.0)
    return b


def to_zone(b, origin, facing):
    """Zone placements [key, x, y, z, yaw, scale, flags] of a building whose front faces zone direction `facing`."""
    psi = math.atan2(-facing[0], facing[1])
    gx0, gz0 = -origin[0], origin[1]
    out = []
    for p in b.pieces:
        rx, rz = rot(psi, p.x, p.z)
        out.append([p.key, -(gx0 + rx), p.y, gz0 + rz, -(psi + p.yaw), list(p.scale), p.flags])
    return out
