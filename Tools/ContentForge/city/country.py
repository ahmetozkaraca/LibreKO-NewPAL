"""Outside the walls: farmsteads with fenced fields, and the two ruins (the old watch and the fallen chapel).

Farm buildings stand on flattened pads (the layout's `ground.pads` with `flatten`); ruins and field dressing
follow the terrain (flag 1).
"""
import math

from . import plan, town
from .compose import GROUNDED, STRUCTURE, Block, Building, FRONT, LEFT, RIGHT, BACK, pick_palette, to_zone
from .nature import Ground

V = "village/"
P = "props/"
N = "nature/"
DETAIL = 4
FENCE = V + "Prop_WoodenFence_Single"
FENCE_LEN = 2.0
ROW_GAP = 1.6
PLANT_GAP = 1.1
PAD_FLOOR = 0.05
RUIN_FOOT = 0.35
WALL_BACK = 0.42

FARMS = [
    {"name": "farm_ne", "yard": (596.0, 684.0), "facing": (0.0, -1.0), "barn": (612.0, 683.0),
     "fields": [(626.0, 664.0, 620.0, 652.0, "grain"), (596.0, 622.0, 620.0, 660.0, "greens"),
                (626.0, 664.0, 656.0, 690.0, "orchard")]},
    {"name": "farm_se", "yard": (598.0, 350.0), "facing": (0.0, 1.0), "barn": (614.0, 352.0),
     "fields": [(626.0, 668.0, 366.0, 404.0, "grain"), (590.0, 622.0, 368.0, 404.0, "grain"),
                (628.0, 668.0, 342.0, 362.0, "greens")]},
    {"name": "farm_nw", "yard": (404.0, 640.0), "facing": (1.0, 0.0), "barn": None,
     "fields": [(414.0, 452.0, 620.0, 648.0, "grain")]},
    {"name": "farm_sw", "yard": (404.0, 386.0), "facing": (1.0, 0.0), "barn": None,
     "fields": [(414.0, 452.0, 374.0, 404.0, "greens")]},
]
CROPS = {"grain": [("Grass_Wispy_Tall", 0.75), ("Grass_Wispy_Short", 0.9)],
         "greens": [("Clover_2", 0.55), ("Plant_7", 0.9), ("Clover_1", 0.5)],
         "orchard": [("CommonTree_5", 0.45), ("CommonTree_1", 0.42)]}


def rect_poly(x0, x1, z0, z1):
    return [[x0, z0], [x1, z0], [x1, z1], [x0, z1]]


class Country:
    def __init__(self, rng, zone):
        self.rng = rng
        self.zone = zone
        self.ground = Ground(zone["stem"], (zone.get("water") or {}).get("level"))
        self.items, self.boxes, self.pads, self.surfaces, self.areas = [], [], [], [], []

    def h(self, x, z):
        j, i = self.ground.cell(x, z)
        return float(self.ground.h[j, i])

    def add(self, key, x, z, yaw=0.0, scale=1.0, y=0.0, flags=GROUNDED):
        sc = [float(scale)] * 3 if isinstance(scale, (int, float)) else list(scale)
        self.items.append([key, float(x), float(y), float(z), float(yaw), sc, flags])

    def building(self, lot, b):
        corners = lot.corners()
        floor = max(self.h(x, z) for x, z in corners) + PAD_FLOOR
        town.socle(b, lot, 1.0)
        for p in to_zone(b, (lot.x, lot.z), lot.facing):
            p[2] += floor
            if not p[0].startswith(P):
                p[6] |= STRUCTURE
            self.items.append(p)
        poly = [[round(x, 3), round(z, 3)] for x, z in corners]
        self.pads.append({"polygon": poly, "y": round(floor - PAD_FLOOR, 3), "flatten": True})
        self.boxes.append({"polygon": poly, "y0": round(floor - 1.0, 3), "y1": round(floor + 7.0, 3),
                           "kind": lot.kind})
        x0, x1, z0, z1 = lot.aabb()
        self.areas.append((x0 - 2, x1 + 2, z0 - 2, z1 + 2))

    def farm(self, f):
        rng = self.rng
        yx, yz = f["yard"]
        lot = plan.Lot("house", yx, yz, 8.0, 8.0, f["facing"], f["name"])
        b = Building("farmhouse", palette=pick_palette(rng, roof="brown", stone="sand"))
        blk = Block(b, rng, 0.0, 0.0, 8, 8, 2, "stone", "plaster")
        blk.set_slots(FRONT, 0, ["window", "door", "window", "window"])
        blk.build()
        blk.chimney(1, -1.5, "Prop_Chimney2")
        self.building(lot, b)
        fx, fz = f["facing"]
        for k, (name, s) in enumerate([("Barrel", 1.0), ("Bucket_Wooden_1", 1.0), ("Crate_Wooden", 1.0)]):
            self.add(P + name, yx + fx * 5.2 + fz * (2.0 + k * 0.9), yz + fz * 5.2 - fx * (2.0 + k * 0.9),
                     rng.uniform(0, math.tau), s)
        self.add(V + "Prop_Wagon", yx + fx * 7.0 - fz * 4.0, yz + fz * 7.0 + fx * 4.0, rng.uniform(0, math.tau))
        if f["barn"]:
            bx, bz = f["barn"]
            blot = plan.Lot("stable", bx, bz, 8.0, 12.0, f["facing"], f["name"] + "_barn")
            self.building(blot, town.stable(blot, rng))
        for x0, x1, z0, z1, crop in f["fields"]:
            self.field(x0, x1, z0, z1, crop)

    def field(self, x0, x1, z0, z1, crop):
        rng = self.rng
        self.surfaces.append({"name": "field", "surface": "farmland", "polygon": rect_poly(x0, x1, z0, z1)})
        self.areas.append((x0 - 1, x1 + 1, z0 - 1, z1 + 1))
        gate = rng.randrange(max(1, int((x1 - x0) / FENCE_LEN)))
        for side, (ax, az, bx, bz) in enumerate(((x0, z0, x1, z0), (x1, z0, x1, z1), (x1, z1, x0, z1),
                                                 (x0, z1, x0, z0))):
            length = math.hypot(bx - ax, bz - az)
            n = int(length / FENCE_LEN)
            ux, uz = (bx - ax) / length, (bz - az) / length
            yaw = math.atan2(uz, -ux)
            for k in range(n):
                if side == 0 and k == gate:
                    continue
                t = (k + 0.5) * length / n
                self.add(FENCE, ax + ux * t, az + uz * t, yaw, [length / n / FENCE_LEN, 1.0, 1.0], y=-0.02)
        options = CROPS[crop]
        if crop == "orchard":
            z = z0 + 3.0
            while z < z1 - 2.0:
                x = x0 + 3.0
                while x < x1 - 2.0:
                    name, s = rng.choice(options)
                    self.add(N + name, x + rng.uniform(-0.4, 0.4), z + rng.uniform(-0.4, 0.4), rng.uniform(0, math.tau),
                             s * rng.uniform(0.9, 1.15), flags=GROUNDED | STRUCTURE)
                    x += 6.0
                z += 6.0
            return
        z = z0 + 1.2
        while z < z1 - 0.8:
            x = x0 + 1.0
            name, s = options[int((z - z0) / ROW_GAP) % len(options)]
            while x < x1 - 0.8:
                self.add(N + name, x + rng.uniform(-0.2, 0.2), z + rng.uniform(-0.15, 0.15), rng.uniform(0, math.tau),
                         s * rng.uniform(0.85, 1.1), flags=GROUNDED | DETAIL)
                x += PLANT_GAP
            z += ROW_GAP

    def ruin_wall(self, x, z, yaw, modules, storeys, keep=0.65, stone="Wall_UnevenBrick_Straight"):
        rng = self.rng
        ex, ez = -math.cos(yaw), math.sin(yaw)
        for i in range(modules):
            px, pz = x + ex * (i - (modules - 1) / 2) * 2.0, z + ez * (i - (modules - 1) / 2) * 2.0
            height = rng.randrange(storeys + 1) if rng.random() > keep else storeys
            for k in range(height):
                piece = stone if k == 0 or rng.random() < 0.7 else "Wall_UnevenBrick_Window_Thin_Round"
                self.add(V + piece, px, pz, yaw, 1.0, y=k * 3.0 - RUIN_FOOT, flags=GROUNDED | STRUCTURE)
                bx, bz = px - ez * WALL_BACK, pz + ex * WALL_BACK
                self.add(V + piece, bx, bz, yaw + math.pi, 1.0, y=k * 3.0 - RUIN_FOOT, flags=GROUNDED | STRUCTURE)
            if height == 0 or rng.random() < 0.5:
                for _ in range(rng.choice([2, 3, 4])):
                    self.add(V + rng.choice(["Prop_Brick1", "Prop_Brick2", "Prop_Brick3", "Prop_Brick4"]),
                             px + rng.uniform(-1.5, 1.5), pz + rng.uniform(-1.5, 1.5), rng.uniform(0, math.tau),
                             rng.uniform(1.0, 2.2), y=0.05)
        cx, cz = x, z
        hl = modules
        h0 = min(self.h(x - ex * hl, z - ez * hl), self.h(x + ex * hl, z + ez * hl))
        self.boxes.append({"polygon": [[round(cx + ex * sl * hl + ez * sw * 0.35, 3),
                                        round(cz + ez * sl * hl - ex * sw * 0.35, 3)]
                                       for sl, sw in ((-1, -1), (1, -1), (1, 1), (-1, 1))],
                           "y0": round(h0 - 2.0, 3), "y1": round(h0 + storeys * 3.0 + 2.0, 3), "kind": "ruin"})

    def ruins(self):
        rng = self.rng
        cx, cz = 180.0, 850.0
        for (dx, dz, yaw, m) in ((-9.0, 0.0, math.pi / 2, 3), (9.0, 0.0, math.pi / 2, 3), (0.0, 9.0, 0.0, 3),
                                 (0.0, -9.0, 0.0, 3)):
            self.ruin_wall(cx + dx + 14.0, cz + dz + 10.0, yaw, m, 3 if dz >= 0 else 2)
        for a in range(0, 360, 40):
            r = 30.0 + rng.uniform(-3, 3)
            x, z = cx + math.cos(math.radians(a)) * r, cz + math.sin(math.radians(a)) * r
            if rng.random() < 0.6:
                self.ruin_wall(x, z, math.radians(-a) + math.pi / 2, rng.choice([1, 2, 2]), 1, keep=0.5)
        self.areas.append((cx - 36, cx + 36, cz - 36, cz + 36))
        cx, cz = 880.0, 170.0
        for (dx, dz, yaw, m) in ((-4.0, 0.0, math.pi / 2, 7), (4.0, 0.0, math.pi / 2, 7), (0.0, -7.0, 0.0, 4)):
            self.ruin_wall(cx + dx, cz + dz + 16.0, yaw, m, 2, keep=0.45)
        for row in range(3):
            for col in range(5):
                gx, gz = cx - 12.0 + col * 3.0 + rng.uniform(-0.3, 0.3), cz - 14.0 - row * 3.2
                self.add(V + "Stairs_Exterior_SingleSideThick", gx, gz, rng.uniform(-0.15, 0.15) + math.pi / 2,
                         [0.45, rng.uniform(0.7, 1.0), 0.3], y=-0.1, flags=GROUNDED | STRUCTURE)
        self.areas.append((cx - 30, cx + 30, cz - 30, cz + 34))

    def keep_out(self):
        areas = list(self.areas)

        def test(x, z, r):
            return any(x0 - r <= x <= x1 + r and z0 - r <= z <= z1 + r for x0, x1, z0, z1 in areas)
        return test

    def build(self):
        for f in FARMS:
            self.farm(f)
        self.ruins()
        return self


def build(rng, zone):
    return Country(rng, zone).build()
