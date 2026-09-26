"""Vegetation, rocks and cliff dressing scattered by biome, avoiding water, roads, towns and structures."""
import numpy as np

from props.models import MODELS
from .geo import CELL, polyline_dist, smoothstep
from .noise import fbm

OCC_CELL = 2.0

OAKS = [("cf_tree_oak_a", 3), ("cf_tree_oak_b", 3), ("cf_tree_oak_c", 2)]
PINES = [("cf_tree_pine_a", 3), ("cf_tree_pine_b", 2)]
BIRCHES = [("cf_tree_birch_a", 3), ("cf_tree_birch_b", 2)]
SNOWPINES = [("cf_tree_snowpine_a", 3), ("cf_tree_snowpine_b", 2)]
DEAD = [("cf_tree_dead_a", 1), ("cf_tree_dead_b", 1)]
BUSHES = [("cf_bush_a", 3), ("cf_bush_b", 2)]
GREY_ROCKS = [("cf_rock_a", 4), ("cf_rock_b", 3), ("cf_boulder_a", 1), ("cf_boulder_b", 1)]
RED_ROCKS = [("cf_rock_red_a", 4), ("cf_boulder_red_a", 1)]
SNOW_ROCKS = [("cf_rock_snow_a", 4), ("cf_boulder_snow_a", 1)]
DARK_ROCKS = [("cf_rock_dark_a", 3), ("cf_boulder_dark_a", 1), ("cf_stalagmite_a", 3)]


class Scatter:
    def __init__(self, hf, layout):
        self.hf = hf
        self.lay = layout
        self.pl = layout.pl
        self.rng = np.random.default_rng(hf.seed + 29)
        self.X, self.Z = hf.X, hf.Z
        self.forest = np.zeros_like(hf.H)

    def fb(self, scale, k):
        return fbm(self.X / scale, self.Z / scale, self.hf.seed + 400 + k, 4)

    def near(self, c, r0, r1):
        return smoothstep(r1, r0, self.hf.g.dist(c))

    def spawn(self, name):
        for s in self.hf.zone.get("spawnAreas", []):
            if s["name"] == name:
                return s["center"], s["radiusM"]
        raise KeyError(name)

    def exclusion(self):
        hf = self.hf
        ex = np.zeros_like(hf.H, dtype=bool)
        wet = hf.pool_sd < 4.0
        if hf.level is not None:
            wet |= (hf.sd < 3.0) | (hf.H < hf.level + 0.5)
        for _, p in hf.points:
            wet |= hf.g.dist(p) < 8.0
        self.wet = wet
        ex |= wet
        for pts in hf.roads:
            ex |= polyline_dist(self.X, self.Z, pts) < 7.0
        for pts, hw, _ in self.lay.streets:
            ex |= polyline_dist(self.X, self.Z, pts) < hw + 3.0
        for c, r, _ in self.lay.paved:
            ex |= hf.g.dist(c) < r + 2.0
        for f in hf.flats:
            ex |= hf.g.dist(f["center"]) < hf.flat_radius(f) + 4.0
        for _, p in hf.points:
            ex |= hf.g.dist(p) < 8.0
        ex |= hf.g.edge_dist() < 10.0
        return ex

    def occupancy(self):
        n = int(self.hf.g.size / OCC_CELL) + 1
        occ = np.zeros((n, n), dtype=bool)
        cs = np.arange(n) * OCC_CELL
        for x, z, r in self.pl.discs:
            i0, i1 = max(0, int((z - r) / OCC_CELL)), min(n, int((z + r) / OCC_CELL) + 2)
            j0, j1 = max(0, int((x - r) / OCC_CELL)), min(n, int((x + r) / OCC_CELL) + 2)
            if i0 >= i1 or j0 >= j1:
                continue
            zz, xx = np.meshgrid(cs[i0:i1], cs[j0:j1], indexing="ij")
            occ[i0:i1, j0:j1] |= (xx - x) ** 2 + (zz - z) ** 2 < (r + 1.5) ** 2
        return occ

    def candidates(self, spacing, density, mask):
        size = self.hf.g.size
        k = int(size / spacing)
        gx, gz = np.meshgrid(np.arange(k) + 0.5, np.arange(k) + 0.5)
        x = (gx + self.rng.uniform(-0.45, 0.45, gx.shape)) * spacing
        z = (gz + self.rng.uniform(-0.45, 0.45, gz.shape)) * spacing
        x, z = x.ravel(), z.ravel()
        i = np.clip(np.round(z / CELL).astype(int), 0, self.hf.g.n - 1)
        j = np.clip(np.round(x / CELL).astype(int), 0, self.hf.g.n - 1)
        oi = np.clip(np.round(z / OCC_CELL).astype(int), 0, self.occ.shape[0] - 1)
        oj = np.clip(np.round(x / OCC_CELL).astype(int), 0, self.occ.shape[1] - 1)
        keep = (self.rng.random(len(x)) < density[i, j]) & mask[i, j] & ~self.occ[oi, oj]
        return x[keep], z[keep]

    def place(self, x, z, table, scale=(0.8, 1.25), sink=0.25, sink_frac=0.0, max_slope=None):
        if len(x) == 0:
            return
        names = [n for n, _ in table]
        w = np.array([wt for _, wt in table], float)
        pick = self.rng.choice(len(names), size=len(x), p=w / w.sum())
        s = self.rng.uniform(*scale, len(x))
        yaw = self.rng.uniform(0, 2 * np.pi, len(x))
        y = self.hf.g.sample(self.hf.H, x, z)
        slope = self.hf.g.sample(self.hf.slope, x, z)
        for k in range(len(x)):
            if max_slope is not None and slope[k] > max_slope:
                continue
            m = MODELS[names[pick[k]]]
            self.pl.add(m.name, float(x[k]), float(z[k]), float(yaw[k]), float(s[k]),
                        y=float(y[k]) - sink - sink_frac * m.radius * s[k], collide=bool(m.collision))

    def build(self):
        self.ex = self.exclusion()
        self.occ = self.occupancy()
        SCATTER[self.hf.stem](self)
        return self

    def trees(self, density, table, spacing=5.0, max_slope=32.0):
        self.forest = np.maximum(self.forest, density * ~self.ex)
        ok = ~self.ex & (self.hf.slope < max_slope)
        clump = 0.25 + 0.6 * smoothstep(-0.5, 0.5, self.fb(22, 77 + len(self.pl.items) % 7))
        self.place(*self.candidates(spacing, np.clip(density, 0, 1) * clump, ok), table, max_slope=max_slope)

    def rocks(self, density, table, spacing=16.0):
        ok = ~self.ex
        self.place(*self.candidates(spacing, np.clip(density, 0, 1), ok), table, (0.7, 1.5), sink=0.0,
                   sink_frac=0.25)

    def cliffs(self, name, spacing=18.0, lo=36.0, hi=65.0):
        hf = self.hf
        d = smoothstep(lo, lo + 6, hf.slope) * (1 - smoothstep(hi, hi + 5, hf.slope)) * (hf.P < 0.25)
        ok = (~self.ex | (hf.slope > lo)) & ~self.wet
        ok &= hf.g.edge_dist() > 12.0
        self.place(*self.candidates(spacing, d * 0.8, ok), [(name, 1)], (1.0, 1.8), sink=2.5)


def s_021(sc):
    b = sc.hf
    r = b.g.dist((512, 512))
    f = smoothstep(0.12, 0.42, sc.fb(260, 1)) * 0.75
    for name in ("grove_nw", "grove_sw"):
        c, rad = sc.spawn(name)
        f = np.maximum(f, sc.near(c, rad * 0.5, rad * 1.7) * smoothstep(-0.35, 0.1, sc.fb(70, 5)) * 0.9)
    f = np.maximum(f, smoothstep(380, 470, r) * 0.7 * (0.6 + 0.4 * sc.fb(120, 2)))
    for name in ("meadow_n", "meadow_s", "meadow_w"):
        c, rad = sc.spawn(name)
        f *= 1 - sc.near(c, rad * 0.8, rad * 1.3)
    sc.trees(f, OAKS + [("cf_tree_birch_a", 1), ("cf_tree_pine_a", 1)])
    sc.trees(0.05 + 0.1 * (1 - f), BUSHES + [("cf_tree_oak_c", 1)], spacing=14.0)
    sc.rocks(0.05 + 0.4 * smoothstep(12, 30, b.slope), GREY_ROCKS)


def s_001(sc):
    b = sc.hf
    sc.trees(0.06 + 0.1 * smoothstep(0.2, 0.6, sc.fb(300, 1)), [("cf_tree_acacia_a", 2), ("cf_tree_acacia_b", 2)]
             + DEAD, spacing=16.0)
    sc.trees(0.12 * np.ones_like(b.H), [("cf_bush_dry_a", 1)], spacing=12.0)
    sc.rocks(0.1 + 0.5 * smoothstep(10, 30, b.slope), RED_ROCKS, spacing=14.0)
    sc.cliffs("cf_cliff_red_a")


def s_002(sc):
    b = sc.hf
    f = smoothstep(-0.05, 0.3, sc.fb(330, 1)) * 0.8
    c, rad = sc.spawn("deep_forest")
    f = np.maximum(f, sc.near(c, rad * 0.8, rad * 1.9) * smoothstep(-0.4, 0.0, sc.fb(90, 5)))
    birch = sc.near(sc.spawn("birch_wood")[0], 120, 300) * smoothstep(-0.3, 0.2, sc.fb(110, 6))
    for name in ("green_hills",):
        c, rad = sc.spawn(name)
        f *= 1 - 0.8 * sc.near(c, rad * 0.7, rad * 1.2)
    sc.trees(f * (1 - birch), PINES + OAKS + BIRCHES[:1])
    sc.trees(np.maximum(f, 0.6) * birch, BIRCHES + [("cf_tree_oak_c", 1)])
    sc.trees(0.06 + 0.12 * f, BUSHES, spacing=12.0)
    sc.rocks(0.05 + 0.45 * smoothstep(12, 30, b.slope), GREY_ROCKS)
    sc.cliffs("cf_cliff_a", spacing=24.0, lo=40.0)


def s_011(sc):
    b = sc.hf
    f = smoothstep(0.05, 0.4, sc.fb(250, 1)) * 0.6
    for name in ("west_pines", "east_pines"):
        c, rad = sc.spawn(name)
        f = np.maximum(f, sc.near(c, rad * 0.8, rad * 1.6) * 0.9)
    c, rad = sc.spawn("frozen_lake")
    f *= 1 - sc.near(c, rad * 0.9, rad * 1.1)
    sc.trees(f, SNOWPINES)
    sc.trees(0.05 + 0.08 * f, [("cf_bush_snow_a", 1)], spacing=12.0)
    sc.rocks(0.06 + 0.4 * smoothstep(12, 30, b.slope), SNOW_ROCKS + [("cf_ice_spike_a", 1)])
    sc.cliffs("cf_cliff_snow_a")


def s_030(sc):
    b = sc.hf
    f = smoothstep(760, 880, b.Z) * (0.5 + 0.5 * smoothstep(-0.2, 0.3, sc.fb(160, 1)))
    f = np.maximum(f, smoothstep(360, 470, np.abs(b.X - 512)) * 0.6)
    sc.trees(f, OAKS + PINES[:1])
    sc.trees(0.04 + 0.08 * smoothstep(0.2, 0.6, sc.fb(90, 2)), BUSHES + [("cf_tree_oak_c", 2)], spacing=14.0)
    sc.rocks(0.03 + 0.4 * smoothstep(14, 32, b.slope), GREY_ROCKS)


def s_071(sc):
    b = sc.hf
    f = smoothstep(0.2, 0.55, sc.fb(300, 1)) * 0.6
    sc.trees(f, OAKS[2:] + PINES[:1] + DEAD[:1] + OAKS[:1])
    sc.trees(0.2 + 0.2 * f, [("cf_bush_dry_a", 3), ("cf_tree_dead_a", 1), ("cf_bush_a", 2)], spacing=10.0)
    sc.rocks(0.12 + 0.4 * smoothstep(8, 24, b.slope), GREY_ROCKS, spacing=13.0)


def s_072(sc):
    b = sc.hf
    f = 0.55 + 0.35 * smoothstep(-0.2, 0.3, sc.fb(200, 1))
    f *= smoothstep(-0.45, -0.2, sc.fb(90, 3))
    f *= smoothstep(20, 60, b.sd)
    c, rad = sc.spawn("stream_banks")
    f *= 1 - 0.6 * sc.near(c, rad * 0.5, rad)
    sc.trees(f, OAKS + PINES + BIRCHES, spacing=6.5)
    sc.trees(0.15 + 0.15 * f, BUSHES, spacing=9.0)
    sc.rocks(0.08 + 0.4 * smoothstep(12, 30, b.slope), GREY_ROCKS)


def s_073(sc):
    b = sc.hf
    sc.trees(0.05 + 0.06 * smoothstep(0.1, 0.5, sc.fb(200, 1)), DEAD, spacing=14.0)
    sc.trees(0.06 * np.ones_like(b.H), [("cf_bush_dry_a", 1)], spacing=14.0)
    sc.rocks(0.2 + 0.6 * smoothstep(8, 24, b.slope), GREY_ROCKS, spacing=11.0)
    d = 0.02 * smoothstep(0.3, 0.6, sc.fb(150, 2)) * (b.P < 0.2)
    sc.place(*sc.candidates(20.0, d, ~sc.ex), [("cf_cliff_a", 1)], (0.6, 1.1), sink=1.5)
    sc.cliffs("cf_cliff_a")


def s_061(sc):
    b = sc.hf
    side = smoothstep(-80, -30, b.floor_sd) * (1 - smoothstep(-8, -3, b.floor_sd))
    sc.trees(side * 0.6 * smoothstep(-0.3, 0.2, sc.fb(80, 1)), PINES + OAKS)
    mountain = smoothstep(20, 50, b.floor_sd) * smoothstep(-0.2, 0.3, sc.fb(120, 2)) * 0.8
    ok = b.g.edge_dist() > 10
    sc.forest = np.maximum(sc.forest, mountain)
    sc.place(*sc.candidates(8.0, mountain, ok & (b.slope < 38)), PINES)
    sc.trees(0.1 + 0.2 * smoothstep(0.2, 0.6, sc.fb(90, 3)), BUSHES + OAKS[2:] + PINES[:1], spacing=12.0)
    sc.rocks(0.08 + 0.5 * smoothstep(-12, -2, b.floor_sd) * (b.floor_sd < 0), GREY_ROCKS, spacing=12.0)
    sc.cliffs("cf_cliff_a", spacing=22.0)


def s_048(sc):
    b = sc.hf
    r = b.g.dist((128, 128))
    sc.trees(smoothstep(112, 120, r) * 0.5, BUSHES + [("cf_tree_oak_c", 1)], spacing=8.0)


def s_indoor(sc, table, band=(-7.0, -1.0), density=0.45, spacing=6.0):
    b = sc.hf
    d = smoothstep(band[0], band[0] + 2, b.floor_sd) * (1 - smoothstep(band[1], band[1] + 1, b.floor_sd))
    for _, p in b.points:
        d = d * (b.g.dist(p) > 10)
    sc.place(*sc.candidates(spacing, d * density, np.ones_like(d, dtype=bool)), table,
             (0.8, 1.6), sink=0.2)


def s_032(sc):
    s_indoor(sc, DARK_ROCKS + [("cf_lava_rock_a", 2)])


def s_081(sc):
    s_indoor(sc, DARK_ROCKS, band=(-4.0, -0.5), spacing=5.0)


def s_082(sc):
    b = sc.hf
    hills = smoothstep(2, 12, b.floor_sd)
    sc.forest = hills
    ok = b.g.edge_dist() > 8
    sc.place(*sc.candidates(6.0, hills * 0.8, ok), OAKS + BIRCHES + BUSHES)
    rim = smoothstep(-8, -2, b.floor_sd) * (1 - smoothstep(2, 4, b.floor_sd)) * 0.3
    sc.place(*sc.candidates(6.0, rim, ~sc.ex), BUSHES + [("cf_rock_b", 2), ("cf_column_fallen", 1)])


SCATTER = {
    "zone_021": s_021, "zone_001": s_001, "zone_002": s_002, "zone_011": s_011, "zone_030": s_030,
    "zone_071": s_071, "zone_072": s_072, "zone_073": s_073, "zone_061": s_061, "zone_048": s_048,
    "zone_032": s_032, "zone_081": s_081, "zone_082": s_082,
}
