"""Street life: the market square with its fountain and stalls, street lamps, clutter at the house fronts,
gardens and trees in the courtyards, and guard posts at the gates. Free-standing props sit on the terrain
(flag 1, y is an offset above the ground)."""
import math

import numpy as np

from . import plan
from .compose import GROUNDED, STRUCTURE

V = "village/"
P = "props/"
N = "nature/"
OWN = "own/"
DETAIL = 4
LAMP_POST = V + "Corner_Exterior_Wood"
LAMP = P + "Lantern_Wall"
LAMP_POST_SCALE = [1.3, 1.25, 1.3]
LAMP_POST_TOP = 3.0 * 1.25
LAMP_SPACING = 17.0
LAMP_LIGHT = (0.95, LAMP_POST_TOP - 0.55)
STALL_TOP = 0.93
FOUNTAIN = (512.0, 517.0)
FOUNTAIN_APOTHEM = 3.6
FOUNTAIN_RIM = 0.3
FOUNTAIN_WALL = 0.9
OCC_CELL = 1.0
KEEP_CLEAR = 2.5


def it(key, x, z, yaw=0.0, scale=1.0, y=0.0, flags=GROUNDED):
    sc = [float(scale)] * 3 if isinstance(scale, (int, float)) else list(scale)
    return [key, float(x), float(y), float(z), float(yaw), sc, flags]


def yaw_face(fx, fz):
    return math.atan2(fx, fz)


def local(x, z, yaw, lx, lz):
    """Zone point at (lx, lz) in a frame whose +z faces zone yaw `yaw` (placement convention)."""
    ex = (-math.cos(yaw), math.sin(yaw))
    ez = (math.sin(yaw), math.cos(yaw))
    return x + ex[0] * lx + ez[0] * lz, z + ex[1] * lx + ez[1] * lz


def lamp(x, z, yaw, ground=None):
    """A lamp post with a hanging lantern: its pieces and the lantern's light (y above the terrain when no
    ground height is given)."""
    pieces = [it(LAMP_POST, x, z, yaw, LAMP_POST_SCALE, flags=GROUNDED | STRUCTURE),
              it(LAMP, x, z, yaw, 1.0, y=LAMP_POST_TOP - 1.3)]
    lx, lz = local(x, z, yaw, 0.0, LAMP_LIGHT[0])
    base = plan.ground_y(lx, lz) if ground is None else ground
    return pieces, (lx, base + LAMP_LIGHT[1], lz)


class Dresser:
    def __init__(self, rng, city, design_points):
        self.rng = rng
        self.city = city
        self.items = []
        self.lights = []
        self.boxes = []
        self.clear = [tuple(p["at"]) for p in city["points"]] + [tuple(p) for p in design_points]
        self.occ = self.occupancy()

    def add(self, *a, **kw):
        self.items.append(it(*a, **kw))

    def clear_of_points(self, x, z, r=KEEP_CLEAR):
        return all((x - px) ** 2 + (z - pz) ** 2 >= r * r for px, pz in self.clear)

    def occupancy(self):
        x0, z0 = plan.WALL_X[0], plan.WALL_Z[0]
        nx = int((plan.WALL_X[1] - x0) / OCC_CELL) + 1
        nz = int((plan.WALL_Z[1] - z0) / OCC_CELL) + 1
        xs = x0 + (np.arange(nx) + 0.5) * OCC_CELL
        zs = z0 + (np.arange(nz) + 0.5) * OCC_CELL
        X, Z = np.meshgrid(xs, zs)
        free = np.ones(X.shape, dtype=bool)
        inside = np.vectorize(lambda a, b: plan.inside_wall(a, b, plan.WALL_THICK / 2 + plan.RING_LANE))(X, Z)
        free &= inside
        for r in plan.open_areas():
            free &= ~((X >= r[0] - 1) & (X <= r[1] + 1) & (Z >= r[2] - 1) & (Z <= r[3] + 1))
        for lot in self.city["lots"]:
            bx0, bx1, bz0, bz1 = lot.aabb()
            free &= ~((X >= bx0 - 1.2) & (X <= bx1 + 1.2) & (Z >= bz0 - 1.2) & (Z <= bz1 + 1.2))
        self.grid = (x0, z0, X, Z)
        return free

    def take(self, x, z, r):
        x0, z0, X, Z = self.grid
        i0, i1 = int((z - r - z0) / OCC_CELL), int((z + r - z0) / OCC_CELL) + 1
        j0, j1 = int((x - r - x0) / OCC_CELL), int((x + r - x0) / OCC_CELL) + 1
        if i0 < 0 or j0 < 0 or i1 > self.occ.shape[0] or j1 > self.occ.shape[1]:
            return False
        if not self.occ[i0:i1, j0:j1].all():
            return False
        self.occ[i0:i1, j0:j1] = False
        return True

    # Square

    def fountain(self):
        fx, fz = FOUNTAIN
        side = 2 * FOUNTAIN_APOTHEM * math.tan(math.pi / 8)
        for k in range(8):
            a = k * math.pi / 4
            ux, uz = math.cos(a), math.sin(a)
            px, pz = fx + ux * FOUNTAIN_APOTHEM, fz + uz * FOUNTAIN_APOTHEM
            self.add(V + "Stairs_Exterior_SingleSideThick", px, pz, yaw_face(-uz, ux), [1.0, 0.7, side / 2 * 1.02],
                     y=-0.1, flags=GROUNDED | STRUCTURE)
            cx, cz = fx + ux * (FOUNTAIN_APOTHEM + 0.05), fz + uz * (FOUNTAIN_APOTHEM + 0.05)
            self.add(V + "Prop_ExteriorBorder_Straight1", cx, cz, yaw_face(-ux, -uz), [side / 2 * 1.1, 1.0, 0.6],
                     y=0.58, flags=GROUNDED | STRUCTURE)
        self.add(OWN + "Water_Octagon", fx, fz, 0.0, [FOUNTAIN_APOTHEM - 0.15, 1.0, FOUNTAIN_APOTHEM - 0.15],
                 y=0.42, flags=GROUNDED | STRUCTURE)
        self.add(V + "Prop_Chimney2", fx, fz, 0.3, [0.7, 0.9, 0.7], y=-0.2, flags=GROUNDED | STRUCTURE)
        self.add(P + "Vase_2", fx, fz, 0.0, 1.3, y=2.5)
        for k in range(4):
            a = k * math.pi / 2 + math.pi / 4
            bx, bz = fx + math.cos(a) * 6.8, fz + math.sin(a) * 6.8
            if self.clear_of_points(bx, bz, 1.8):
                self.add(P + "Bench", bx, bz, yaw_face(-math.cos(a), -math.sin(a)))
        self.clear.append(FOUNTAIN)
        half = FOUNTAIN_APOTHEM + FOUNTAIN_RIM
        g = plan.ground_y(fx, fz)
        self.boxes.append({"polygon": [[fx - half, fz - half], [fx + half, fz - half], [fx + half, fz + half],
                                       [fx - half, fz + half]], "y0": round(g - 1.0, 3),
                           "y1": round(g + FOUNTAIN_WALL, 3), "kind": "fountain"})

    def stall(self, x, z, yaw, cart=False):
        rng = self.rng
        if cart:
            self.add(P + "Stall_Cart_Empty", x, z, yaw)
            spots = [(-1.5, 0.0), (-0.6, 0.0), (0.3, 0.0)]
        else:
            self.add(P + "Stall_Empty", x, z, yaw)
            spots = [(-0.5, 0.0), (0.4, 0.05)]
        goods = [("FarmCrate_Apple", 1.0), ("FarmCrate_Carrot", 1.0), ("FarmCrate_Apple", 1.0), ("Vase_4", 0.8),
                 ("Pot_1_Lid", 1.0), ("SmallBottles_1", 1.3), ("Bottle_1", 1.2), ("Coin_Pile", 1.0),
                 ("Scroll_1", 1.2), ("Pouch_Large", 1.2), ("Mug", 1.3)]
        for lx, lz in spots:
            name, s = rng.choice(goods)
            px, pz = local(x, z, yaw, lx, lz)
            self.add(P + name, px, pz, yaw + rng.uniform(-0.3, 0.3), s, y=STALL_TOP)
        behind = [("Barrel", 1.0), ("Crate_Wooden", 1.0), ("Bag", 1.0), ("Barrel_Apples", 1.0),
                  ("FarmCrate_Empty", 1.0), ("Bucket_Wooden_1", 1.0)]
        for _ in range(rng.choice([1, 2, 2, 3])):
            name, s = rng.choice(behind)
            px, pz = local(x, z, yaw, rng.uniform(-1.1, 1.1), rng.uniform(-1.25, -0.85))
            self.add(P + name, px, pz, rng.uniform(0, math.tau), s)

    def stall_row(self, x, z0, z1, yaw):
        z = z0
        while z <= z1:
            if self.clear_of_points(x, z, 2.2):
                self.stall(x, z, yaw, cart=self.rng.random() < 0.25)
            z += self.rng.choice([2.8, 3.1, 3.4])

    def market(self):
        x0, x1, z0, z1 = plan.SQUARE
        east, west = math.pi / 2, -math.pi / 2
        for x, yaw in ((x0 + 2.0, west), (x0 + 7.5, east), (x0 + 10.5, west), (x0 + 16.0, east)):
            self.stall_row(x, z0 + 2.5, z0 + 15.0, yaw)
        for x, yaw in ((x1 - 2.0, east), (x1 - 7.5, west), (x1 - 10.5, east), (x1 - 16.0, west)):
            self.stall_row(x, z0 + 2.5, z0 + 15.0, yaw)
        self.stall_row(x0 + 2.0, z1 - 14.0, z1 - 5.0, west)
        for wx, wz, yaw in ((x0 + 9.0, z1 - 8.0, 1.3), (x1 - 4.0, z0 + 20.5, -0.2)):
            self.add(V + "Prop_Wagon", wx, wz, yaw)
            for k, name in enumerate(["FarmCrate_Carrot", "FarmCrate_Apple", "Bag"]):
                px, pz = local(wx, wz, yaw, 0.0, -1.0 - k * 0.8)
                self.add(P + name, px, pz, yaw, y=0.55)
        for x, z in ((x0 + 0.8, z0 + 0.8), (x1 - 0.8, z0 + 0.8), (x0 + 0.8, z1 - 0.8), (x1 - 0.8, z1 - 0.8)):
            self.lamp(x, z, yaw_face(plan.CENTER[0] - x, plan.CENTER[1] - z))
        for x, z in ((x0 + 1.5, (z0 + z1) / 2 + 9), (x1 - 1.5, (z0 + z1) / 2 + 9), (x0 + 1.5, z0 + 19.0),
                     (x1 - 1.5, z0 + 19.0)):
            if self.clear_of_points(x, z, 2.5):
                self.planter_tree(x, z)

    def planter_tree(self, x, z):
        for k in range(4):
            a = k * math.pi / 2
            px, pz = local(x, z, a, 0.0, 1.0)
            self.add(V + "Prop_ExteriorBorder_Straight1", px, pz, a + math.pi, [1.0, 2.2, 0.35],
                     flags=GROUNDED | STRUCTURE)
        self.add(N + self.rng.choice(["CommonTree_1", "CommonTree_2", "CommonTree_5"]), x, z,
                 self.rng.uniform(0, math.tau), self.rng.uniform(0.7, 0.85), flags=GROUNDED | STRUCTURE)
        self.add(N + "Grass_Common_Short", x + 0.3, z - 0.2, 0.0, 0.6, flags=GROUNDED | DETAIL)

    def banner_pole(self, x, z, yaw, which="Banner_1"):
        self.add(LAMP_POST, x, z, yaw, [1.4, 1.45, 1.4], flags=GROUNDED | STRUCTURE)
        self.add(P + which, x, z, yaw, 1.0, y=3.0 * 1.45 - 0.3)

    def lamp(self, x, z, yaw):
        pieces, light = lamp(x, z, yaw)
        self.items += pieces
        self.lights.append(light)

    # Streets

    def street_lamps(self):
        for name, surface, (x0, x1, z0, z1) in plan.STREETS:
            if surface != "cobble":
                continue
            along_x = (x1 - x0) > (z1 - z0)
            length = (x1 - x0) if along_x else (z1 - z0)
            n = int(length // LAMP_SPACING)
            for k in range(1, n):
                t = k * length / n
                side = 1 if k % 2 else -1
                if along_x:
                    x, z = x0 + t, (z1 + 0.7 if side > 0 else z0 - 0.7)
                    yaw = yaw_face(0.0, -side)
                else:
                    x, z = (x1 + 0.7 if side > 0 else x0 - 0.7), z0 + t
                    yaw = yaw_face(-side, 0.0)
                if not plan.inside_wall(x, z, plan.WALL_THICK / 2 + 2.0):
                    continue
                if self.clear_of_points(x, z, 2.2) and not self.blocked_by_lot(x, z, 0.4):
                    self.lamp(x, z, yaw)

    def blocked_by_lot(self, x, z, pad):
        for lot in self.city["lots"]:
            bx0, bx1, bz0, bz1 = lot.aabb()
            if bx0 - pad <= x <= bx1 + pad and bz0 - pad <= z <= bz1 + pad:
                return True
        return False

    def front_clutter(self):
        rng = self.rng
        stuff = [("Barrel", 1.0), ("Crate_Wooden", 1.0), ("Bag", 1.0), ("Bucket_Wooden_1", 1.0),
                 ("Barrel", 1.0), ("Vase_2", 0.9), ("FarmCrate_Empty", 1.0)]
        for lot in self.city["lots"]:
            if lot.kind != "house" or rng.random() > 0.4:
                continue
            fx, fz = lot.facing
            rx, rz = fz, -fx
            side = rng.choice([-1, 1])
            base = (lot.x + fx * (lot.depth / 2 + 0.55) + rx * side * (lot.front / 2 - 0.6),
                    lot.z + fz * (lot.depth / 2 + 0.55) + rz * side * (lot.front / 2 - 0.6))
            for k in range(rng.choice([1, 2, 3])):
                x = base[0] - rx * side * k * 0.8
                z = base[1] - rz * side * k * 0.8
                if not self.clear_of_points(x, z, 1.8):
                    continue
                name, s = rng.choice(stuff)
                self.add(P + name, x, z, rng.uniform(0, math.tau), s)
            if rng.random() < 0.5:
                x = lot.x + fx * (lot.depth / 2 + 0.4) - rx * side * (lot.front / 2 - 0.5)
                z = lot.z + fz * (lot.depth / 2 + 0.4) - rz * side * (lot.front / 2 - 0.5)
                if self.clear_of_points(x, z, 1.8):
                    self.add(N + rng.choice(["Bush_Common_Flowers", "Plant_1", "Flower_3_Group", "Flower_4_Group"]),
                             x, z, rng.uniform(0, math.tau), rng.uniform(0.45, 0.7), flags=GROUNDED)

    # Courtyards

    def courtyards(self):
        rng = self.rng
        x0, z0, X, Z = self.grid
        cand = np.argwhere(self.occ)
        rng_np = np.random.default_rng(plan.SEED)
        rng_np.shuffle(cand)
        trees = ["CommonTree_1", "CommonTree_2", "CommonTree_3", "CommonTree_4", "CommonTree_5"]
        placed_trees = 0
        for i, j in cand:
            x, z = x0 + (j + 0.5) * OCC_CELL, z0 + (i + 0.5) * OCC_CELL
            roll = rng.random()
            if roll < 0.04 and self.take(x, z, 3.0):
                self.add(N + rng.choice(trees), x, z, rng.uniform(0, math.tau), rng.uniform(0.75, 1.05),
                         flags=GROUNDED | STRUCTURE)
                placed_trees += 1
            elif roll < 0.07 and self.take(x, z, 1.6):
                self.add(N + rng.choice(["Bush_Common", "Bush_Common_Flowers"]), x, z, rng.uniform(0, math.tau),
                         rng.uniform(0.7, 1.1))
            elif roll < 0.075 and self.take(x, z, 2.2):
                self.garden(x, z, rng.uniform(0, math.pi))
            elif roll < 0.08 and self.take(x, z, 1.8):
                self.woodpile(x, z, rng.uniform(0, math.tau))
            elif roll < 0.2:
                self.add(N + rng.choice(["Grass_Common_Short", "Grass_Wispy_Short", "Grass_Common_Tall",
                                         "Clover_1", "Petal_2", "Petal_5"]),
                         x + rng.uniform(-0.4, 0.4), z + rng.uniform(-0.4, 0.4), rng.uniform(0, math.tau),
                         rng.uniform(0.6, 1.0), flags=GROUNDED | DETAIL)
        return placed_trees

    def garden(self, x, z, yaw):
        for k in range(4):
            a = yaw + k * math.pi / 2
            px, pz = local(x, z, a, 0.0, 2.0)
            self.add(V + "Prop_WoodenFence_Single" if k != 0 else V + "Prop_WoodenFence_Extension1", px, pz, a)
        for lx in (-1.0, 0.0, 1.0):
            for lz in (-0.8, 0.8):
                px, pz = local(x, z, yaw, lx, lz)
                self.add(N + self.rng.choice(["Plant_7", "Clover_2", "Flower_4_Single", "Plant_1"]), px, pz,
                         self.rng.uniform(0, math.tau), self.rng.uniform(0.5, 0.8), flags=GROUNDED | DETAIL)

    def woodpile(self, x, z, yaw):
        for k in range(3):
            px, pz = local(x, z, yaw, 0.0, (k - 1) * 0.55)
            self.add(V + "Roof_Log", px, pz, yaw + math.pi / 2, [0.9, 0.9, 0.18], y=-3.8 * 0.9 + 0.05)
        px, pz = local(x, z, yaw, 0.0, 0.0)
        self.add(V + "Roof_Log", px, pz, yaw + math.pi / 2, [0.9, 0.9, 0.18], y=-3.8 * 0.9 + 0.55)
        ax, az = local(x, z, yaw, 1.3, 0.3)
        self.add(P + "Axe_Bronze", ax, az, yaw, 1.0, y=0.38)

    # Gates

    def gates(self):
        for name, g in plan.GATES.items():
            gx, gz = g["at"]
            ox, oz = g["out"]
            ax, az = oz, -ox
            for sgn in (-1, 1):
                x = gx + ox * 7.0 + ax * sgn * 4.2
                z = gz + oz * 7.0 + az * sgn * 4.2
                self.banner_pole(x, z, yaw_face(ox, oz), "Banner_1" if sgn < 0 else "Banner_2")
                x = gx - ox * 6.8 + ax * sgn * 3.6
                z = gz - oz * 6.8 + az * sgn * 3.6
                self.lamp(x, z, yaw_face(-ox, -oz))
            px, pz = gx - ox * 8.5 + ax * 5.2, gz - oz * 8.5 + az * 5.2
            if self.clear_of_points(px, pz, 1.5):
                self.add(P + "WeaponStand", px, pz, yaw_face(ax, az))
                bx, bz = px - ox * 1.5, pz - oz * 1.5
                self.add(P + "Barrel", bx, bz, 0.4)
                self.add(P + "Shield_Wooden", px + ax * 0.9, pz + az * 0.9, yaw_face(ax, az), 1.0, y=0.32)

    def build(self):
        self.fountain()
        self.market()
        self.gates()
        self.street_lamps()
        self.front_clutter()
        self.courtyards()
        return self


def build(rng, city, design_points):
    return Dresser(rng, city, design_points).build()
