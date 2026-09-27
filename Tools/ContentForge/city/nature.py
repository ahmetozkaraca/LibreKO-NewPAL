"""Vegetation and rocks of zone 21 from the Stylized Nature MegaKit: woods on the rim and in the groves,
scattered trees, bushes and flowers on the meadows, reeds of grass along the river, rocks on the slopes.
Everything sits on the terrain (flag 1). Water, roads, the city, the farms and the design points stay clear;
spawn areas keep open ground in their middle."""
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image

from . import plan
from .compose import GROUNDED, STRUCTURE
from terrain.noise import fbm

N = "nature/"
DETAIL = 4
REPO = Path(__file__).resolve().parents[3]
TERRAIN = REPO / "Client" / "assets" / "terrain"
REGIONS = REPO / "Tools" / "ContentForge" / "terrain3d" / "out"
CLASSIC_CELL = 4.0
WOOD_EDGE = 0.35
STEP = 6.0
NOISE_CELL = 8.0
EDGE_WOODS = 170.0
CITY_MARGIN = 14.0
POINT_CLEAR = 9.0
ROAD_LAYERS = ("cobble", "dirt", "paving")
DECIDUOUS = ["CommonTree_1", "CommonTree_2", "CommonTree_3", "CommonTree_4", "CommonTree_5"]
PINES = ["Pine_1", "Pine_2", "Pine_3", "Pine_4", "Pine_5"]
OLD = ["TwistedTree_1", "TwistedTree_2", "TwistedTree_3", "TwistedTree_4", "TwistedTree_5"]
DEAD = ["DeadTree_1", "DeadTree_2", "DeadTree_3", "DeadTree_4", "DeadTree_5"]
ROCKS = ["Rock_Medium_1", "Rock_Medium_2", "Rock_Medium_3"]
MEADOW = ["Grass_Common_Short", "Grass_Common_Tall", "Grass_Wispy_Short", "Grass_Wispy_Tall", "Clover_1",
          "Clover_2", "Flower_3_Group", "Flower_4_Group", "Petal_1", "Petal_2", "Petal_3", "Petal_5", "Plant_7"]
UNDER = ["Fern_1", "Mushroom_Common", "Plant_1", "Grass_Wispy_Tall", "Clover_2", "Mushroom_Laetiporus"]


class Ground:
    """The zone's terrain files: height, water, road paint."""

    def __init__(self, stem, level):
        d = TERRAIN / stem
        t3d = d / "terrain3d.json"
        self.step = json.loads(t3d.read_text(encoding="utf-8"))["cellSize"] if t3d.exists() else CLASSIC_CELL
        img = Image.open(d / "heightmap.png")
        self.n = img.size[0]
        self.h = np.asarray(img).copy().view("<f4").reshape(self.n, self.n).astype(np.float64)
        splat = np.asarray(Image.open(d / "splat.png"))
        names = [l["texture"] for l in json.loads((d / "ground.json").read_text(encoding="utf-8"))["layers"]]
        road = [i for i, name in enumerate(names) if name in ROAD_LAYERS]
        a, b, t = splat[..., 0], splat[..., 1], splat[..., 2] / 255.0
        self.road = np.isin(a, road) * (1 - t) + np.isin(b, road) * t
        self.level = level

    def cell(self, x, z):
        i = int(np.clip(round(x / self.step), 0, self.n - 1))
        j = int(np.clip(round(z / self.step), 0, self.n - 1))
        return j, i

    def height(self, x, z):
        j, i = self.cell(x, z)
        return float(self.h[j, i])

    def window(self, field, x, z, r):
        j, i = self.cell(x, z)
        k = max(1, int(round(r / self.step)))
        return field[max(0, j - k):j + k + 1, max(0, i - k):i + k + 1]

    def wet(self, x, z, margin=1.2):
        win = self.window(self.h, x, z, 4.0)
        return self.level is not None and float(win.min()) < self.level + margin

    def on_road(self, x, z):
        return float(self.window(self.road, x, z, 4.0).max()) > 0.35

    def slope(self, x, z):
        j, i = self.cell(x, z)
        k = max(1, int(round(2.0 / self.step)))
        j0, j1, i0, i1 = max(0, j - k), min(self.n - 1, j + k), max(0, i - k), min(self.n - 1, i + k)
        dx = (self.h[j, i1] - self.h[j, i0]) / ((i1 - i0) * self.step)
        dz = (self.h[j1, i] - self.h[j0, i]) / ((j1 - j0) * self.step)
        return math.degrees(math.atan(math.hypot(dx, dz)))


def regions(stem):
    """What the terrain generator publishes for other generators (woods, fields, bridges, roads)."""
    path = REGIONS / f"{stem}_regions.json"
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else {}


def it(key, x, z, yaw, scale, flags=GROUNDED, y=0.0):
    return [N + key, float(x), float(y), float(z), float(yaw), [float(scale)] * 3, flags]


class Nature:
    def __init__(self, rng, city, zone, keep_out):
        self.rng = rng
        self.zone = zone
        self.size = zone["sizeM"]
        self.ground = Ground(zone["stem"], (zone.get("water") or {}).get("level"))
        self.points = [tuple(p) for p in city["must_walk"]]
        self.keep_out = keep_out
        self.items = []
        self.seed = plan.SEED * 7
        self.regions = regions(zone["stem"])
        c = (np.arange(int(self.size / NOISE_CELL) + 1) + 0.5) * NOISE_CELL
        gx, gz = np.meshgrid(c, c)
        self.fields = {k: fbm(gx / scale, gz / scale, self.seed + k, 4) for k, scale in ((1, 160.0), (5, 90.0))}

    def noise(self, x, z, k):
        f = self.fields[k]
        return float(f[min(f.shape[0] - 1, int(z / NOISE_CELL)), min(f.shape[1] - 1, int(x / NOISE_CELL))])

    def blocked(self, x, z, r):
        if plan.inside_wall(x, z, -CITY_MARGIN - r):
            return True
        edge = min(x, z, self.size - x, self.size - z)
        if edge < 8.0:
            return True
        if any((x - px) ** 2 + (z - pz) ** 2 < (POINT_CLEAR + r) ** 2 for px, pz in self.points):
            return True
        for poly_test in self.keep_out:
            if poly_test(x, z, r):
                return True
        return self.ground.wet(x, z) or self.ground.on_road(x, z)

    def spawn_open(self, x, z):
        """1 in the open middle of a spawn area, 0 outside it."""
        best = 0.0
        for s in self.zone.get("spawnAreas", []):
            d = math.hypot(x - s["center"][0], z - s["center"][1]) / s["radiusM"]
            best = max(best, float(np.clip(1.2 - d * 1.4, 0.0, 1.0)))
        return best

    def woods(self, x, z):
        edge = min(x, z, self.size - x, self.size - z)
        rim = float(np.clip(1.0 - (edge - 40.0) / EDGE_WOODS, 0.0, 1.0))
        patches = float(np.clip((self.noise(x, z, 1) - 0.05) * 2.2, 0.0, 1.0))
        woods = 0.0
        for w in self.regions.get("woods", []):
            d = math.hypot(x - w["center"][0], z - w["center"][1]) / w["radiusM"]
            woods = max(woods, float(np.clip((1.0 - d) / WOOD_EDGE, 0.0, 1.0)))
        return max(rim * 0.6, patches * 0.35, woods)

    def tree_kind(self, x, z, wood):
        rng = self.rng
        pine_bias = float(np.clip((z - 700.0) / 250.0, 0.0, 1.0)) + 0.25 * float(np.clip(self.noise(x, z, 5), 0, 1))
        undead = math.hypot(x - 880, z - 170) < 150 or math.hypot(x - 180, z - 850) < 110
        if undead and rng.random() < 0.45:
            return rng.choice(DEAD), rng.uniform(0.7, 1.0)
        if wood < 0.5 and rng.random() < 0.12:
            return rng.choice(OLD), rng.uniform(0.55, 0.8)
        if rng.random() < 0.2 + 0.55 * pine_bias:
            return rng.choice(PINES), rng.uniform(1.3, 2.0)
        return rng.choice(DECIDUOUS), rng.uniform(1.1, 1.7)

    def build(self):
        rng = self.rng
        n = int(self.size / STEP)
        trees = 0
        for gj in range(n):
            for gi in range(n):
                x = (gi + rng.random()) * STEP
                z = (gj + rng.random()) * STEP
                wood = self.woods(x, z)
                open_ = self.spawn_open(x, z)
                p_tree = (0.025 + 0.8 * wood) * (1.0 - 0.85 * open_)
                roll = rng.random()
                if roll < p_tree:
                    if self.blocked(x, z, 2.0) or self.ground.slope(x, z) > 32.0:
                        continue
                    kind, s = self.tree_kind(x, z, wood)
                    self.items.append(it(kind, x, z, rng.uniform(0, math.tau), s, GROUNDED | STRUCTURE, y=-0.1))
                    trees += 1
                    if wood > 0.4 and rng.random() < 0.35:
                        ux, uz = x + rng.uniform(-2.5, 2.5), z + rng.uniform(-2.5, 2.5)
                        if not self.blocked(ux, uz, 0.5):
                            name = rng.choice(UNDER)
                            scale = rng.uniform(0.25, 0.4) if name == "Fern_1" else rng.uniform(0.6, 1.0)
                            self.items.append(it(name, ux, uz, rng.uniform(0, math.tau), scale, GROUNDED | DETAIL))
                    continue
                roll -= p_tree
                if roll < 0.035 + 0.05 * wood:
                    if not self.blocked(x, z, 1.0):
                        name = rng.choice(["Bush_Common", "Bush_Common_Flowers", "Bush_Common"])
                        self.items.append(it(name, x, z, rng.uniform(0, math.tau), rng.uniform(0.8, 1.5)))
                    continue
                roll -= 0.035 + 0.05 * wood
                if roll < 0.012 + 0.03 * float(np.clip((self.ground.slope(x, z) - 10.0) / 15.0, 0, 1)):
                    if not self.blocked(x, z, 1.5):
                        self.rocks(x, z)
                    continue
                if roll < 0.35 and self.near_city(x, z) and not self.blocked(x, z, 0.3):
                    for _ in range(rng.choice([1, 2, 3])):
                        gx, gz = x + rng.uniform(-2.5, 2.5), z + rng.uniform(-2.5, 2.5)
                        self.items.append(it(rng.choice(MEADOW), gx, gz, rng.uniform(0, math.tau),
                                             rng.uniform(0.6, 1.1), GROUNDED | DETAIL))
        return self.items, trees

    def near_city(self, x, z):
        return math.hypot(x - plan.CENTER[0], z - plan.CENTER[1]) < 330.0 or self.rng.random() < 0.18

    def rocks(self, x, z):
        rng = self.rng
        for k in range(rng.choice([1, 1, 2, 3])):
            rx, rz = x + rng.uniform(-2.0, 2.0) * k, z + rng.uniform(-2.0, 2.0) * k
            s = rng.uniform(0.5, 1.4) if k else rng.uniform(0.8, 2.2)
            self.items.append(it(rng.choice(ROCKS), rx, rz, rng.uniform(0, math.tau), s, GROUNDED | STRUCTURE,
                                 y=-0.25 * s))


def build(rng, city, zone, keep_out=()):
    items, trees = Nature(rng, city, zone, list(keep_out)).build()
    return items
