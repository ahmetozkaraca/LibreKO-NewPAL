"""Outside the walls: fences, crop rows and farmsteads for the fields the terrain generator paints
(`terrain3d/out/<stem>_regions.json`), and the two ruins (the old watch and the fallen chapel).

Farm buildings stand on pads in the layout (ground never above their floor, a stone socle covers the rest);
ruins and field dressing follow the terrain (flag 1).
"""
import math

from . import plan, town
from .compose import FRONT, GROUNDED, STRUCTURE, Block, Building, pick_palette, to_zone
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

CROPS = [[("Grass_Wispy_Tall", 0.75), ("Grass_Wispy_Short", 0.9)],
         [("Clover_2", 0.55), ("Plant_7", 0.9), ("Clover_1", 0.5)],
         [("Grass_Common_Tall", 0.7), ("Grass_Wispy_Tall", 0.7)]]
FARM_OFFSET = 11.0
FARM_SPACING = 70.0
FIELD_INSET = 1.0


def inside_poly(x, z, poly):
    inside = False
    for i in range(len(poly)):
        (ax, az), (bx, bz) = poly[i], poly[(i + 1) % len(poly)]
        if (az > z) != (bz > z) and x < (bx - ax) * (z - az) / (bz - az) + ax:
            inside = not inside
    return inside


def edge_dist(x, z, poly):
    best = math.inf
    for i in range(len(poly)):
        (ax, az), (bx, bz) = poly[i], poly[(i + 1) % len(poly)]
        ex, ez = bx - ax, bz - az
        t = max(0.0, min(1.0, ((x - ax) * ex + (z - az) * ez) / (ex * ex + ez * ez)))
        best = min(best, math.hypot(x - ax - ex * t, z - az - ez * t))
    return best


class Country:
    def __init__(self, rng, zone, fields):
        self.rng = rng
        self.zone = zone
        self.fields = fields
        self.ground = Ground(zone["stem"], (zone.get("water") or {}).get("level"))
        self.items, self.boxes, self.pads, self.areas = [], [], [], []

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
        self.pads.append({"polygon": poly, "y": round(floor - PAD_FLOOR, 3)})
        self.boxes.append({"polygon": poly, "y0": round(floor - 1.0, 3), "y1": round(floor + 7.0, 3),
                           "kind": lot.kind})
        x0, x1, z0, z1 = lot.aabb()
        self.areas.append((x0 - 2, x1 + 2, z0 - 2, z1 + 2))

    def farmhouse(self, x, z, facing):
        rng = self.rng
        lot = plan.Lot("house", x, z, 8.0, 8.0, facing, "farmhouse")
        b = Building("farmhouse", palette=pick_palette(rng, roof="brown", stone="sand"))
        blk = Block(b, rng, 0.0, 0.0, 8, 8, 2, "stone", "plaster")
        blk.set_slots(FRONT, 0, ["window", "door", "window", "window"])
        blk.build()
        blk.chimney(1, -1.5, "Prop_Chimney2")
        self.building(lot, b)
        fx, fz = facing
        for k, (name, s) in enumerate([("Barrel", 1.0), ("Bucket_Wooden_1", 1.0), ("Crate_Wooden", 1.0)]):
            self.add(P + name, x + fx * 5.2 + fz * (2.0 + k * 0.9), z + fz * 5.2 - fx * (2.0 + k * 0.9),
                     rng.uniform(0, math.tau), s)
        self.add(V + "Prop_Wagon", x + fx * 7.0 - fz * 4.5, z + fz * 7.0 + fx * 4.5, rng.uniform(0, math.tau))
        side = (fz, -fx)
        bx, bz = x + side[0] * 11.0, z + side[1] * 11.0
        if self.site_free(bx, bz, 8.0):
            blot = plan.Lot("stable", bx, bz, 8.0, 12.0, facing, "barn")
            self.building(blot, town.stable(blot, rng))

    def site_free(self, x, z, r):
        if plan.inside_wall(x, z, -20.0):
            return False
        if any(inside_poly(x, z, f["polygon"]) or edge_dist(x, z, f["polygon"]) < r for f in self.fields):
            return False
        if any(x0 - r <= x <= x1 + r and z0 - r <= z <= z1 + r for x0, x1, z0, z1 in self.areas):
            return False
        for dx in (-r, 0.0, r):
            for dz in (-r, 0.0, r):
                if self.ground.on_road(x + dx, z + dz) or self.ground.wet(x + dx, z + dz):
                    return False
        return self.ground.slope(x, z) < 8.0

    def farms(self):
        homes = []
        for k, f in enumerate(self.fields):
            self.field(f["polygon"], f["furrowDeg"], CROPS[k % len(CROPS)])
        for f in self.fields:
            poly = f["polygon"]
            cx = sum(p[0] for p in poly) / len(poly)
            cz = sum(p[1] for p in poly) / len(poly)
            if any(math.hypot(cx - hx, cz - hz) < FARM_SPACING for hx, hz in homes):
                continue
            to_city = (plan.CENTER[0] - cx, plan.CENTER[1] - cz)
            edges = []
            for i in range(len(poly)):
                (ax, az), (bx, bz) = poly[i], poly[(i + 1) % len(poly)]
                mx, mz = (ax + bx) / 2, (az + bz) / 2
                nx, nz = mx - cx, mz - cz
                ln = math.hypot(nx, nz)
                nx, nz = nx / ln, nz / ln
                edges.append((-(nx * to_city[0] + nz * to_city[1]), mx + nx * FARM_OFFSET, mz + nz * FARM_OFFSET,
                              (-nx, -nz)))
            for _, hx, hz, facing in sorted(edges):
                if self.site_free(hx, hz, 6.0):
                    self.farmhouse(hx, hz, facing)
                    homes.append((hx, hz))
                    break

    def field(self, poly, furrow_deg, crops):
        rng = self.rng
        xs, zs = [p[0] for p in poly], [p[1] for p in poly]
        for i in range(len(poly)):
            (ax, az), (bx, bz) = poly[i], poly[(i + 1) % len(poly)]
            length = math.hypot(bx - ax, bz - az)
            n = max(1, int(length / FENCE_LEN))
            ux, uz = (bx - ax) / length, (bz - az) / length
            yaw = math.atan2(uz, -ux)
            gate = rng.randrange(n) if i == 0 else -1
            for k in range(n):
                if k == gate:
                    continue
                t = (k + 0.5) * length / n
                self.add(FENCE, ax + ux * t, az + uz * t, yaw, [length / n / FENCE_LEN, 1.0, 1.0], y=-0.02)
        a = math.radians(furrow_deg)
        ux, uz = math.cos(a), math.sin(a)
        vx, vz = -uz, ux
        cx, cz = sum(xs) / len(xs), sum(zs) / len(zs)
        reach = max(max(xs) - min(xs), max(zs) - min(zs))
        row = 0
        v = -reach
        while v <= reach:
            name, s = crops[row % len(crops)]
            u = -reach
            while u <= reach:
                x = cx + ux * u + vx * v + rng.uniform(-0.2, 0.2)
                z = cz + uz * u + vz * v + rng.uniform(-0.15, 0.15)
                if inside_poly(x, z, poly) and edge_dist(x, z, poly) > FIELD_INSET:
                    self.add(N + name, x, z, rng.uniform(0, math.tau), s * rng.uniform(0.85, 1.1),
                             flags=GROUNDED | DETAIL)
                u += PLANT_GAP
            v += ROW_GAP
            row += 1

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

    def keep_out_fields(self):
        fields = [f["polygon"] for f in self.fields]

        def test(x, z, r):
            return any(inside_poly(x, z, poly) or edge_dist(x, z, poly) < r + FIELD_INSET for poly in fields)
        return test

    def build(self):
        self.ruins()
        self.farms()
        return self


def build(rng, zone, fields):
    return Country(rng, zone, fields).build()
