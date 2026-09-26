"""Height field per zone: biome relief, water beds, flat feature discs, graded roads, borders."""
import zlib

import numpy as np

from . import design
from .geo import Grid, blur, densify, polyline_dist, smooth_polyline, smooth_1d, smoothstep
from .noise import fbm, ridged

WALL_MARGIN = 10.0
OPEN_MARGIN = 6.0
ARENA_WALKWAY = 26.0
SHORE_RISE = 0.5
ROAD_CORE = 3.5
ROAD_FADE = 13.0
BRIDGE_EXTEND = 3.0


class HeightField:
    def __init__(self, zone):
        self.zone = zone
        self.stem = zone["stem"]
        self.seed = zlib.crc32(self.stem.encode()) & 0xFFFF
        self.g = Grid(zone["sizeM"])
        self.X, self.Z = self.g.X, self.g.Z
        w = zone.get("water") or {}
        self.level = w.get("level")
        self.points = design.must_walk(zone)
        self.flats = design.flat_features(zone)
        self.rivers, self.lakes, self.moats = [], [], []
        self.roads = []
        self.bridges = []
        self.islands = []
        self.floor_sd = None
        self.frozen = np.zeros_like(self.X, dtype=bool)
        self.pool_sd = np.full_like(self.X, 1e6)
        self.extra_water = []
        self.falls = []

    def flat_radius(self, f):
        if f["kind"] == "arena":
            return f["radiusM"] + ARENA_WALKWAY
        return f["radiusM"] + (WALL_MARGIN if f.get("walls") else OPEN_MARGIN)

    def protect(self):
        p = np.zeros_like(self.X)
        for _, pt in self.points:
            p = np.maximum(p, smoothstep(55.0, 22.0, self.g.dist(pt)))
        for f in self.zone.get("features", []):
            r = f.get("radiusM", 20.0) + 15.0
            p = np.maximum(p, smoothstep(r + 40.0, r, self.g.dist(f["center"])))
        for s in self.zone.get("spawnAreas", []):
            r = min(0.5 * s["radiusM"], 60.0)
            p = np.maximum(p, smoothstep(r + 30.0, r, self.g.dist(s["center"])))
        return p

    def raw_road_dist(self):
        d = np.full_like(self.X, np.inf)
        for r in self.zone.get("roads", []):
            d = np.minimum(d, polyline_dist(self.X, self.Z, np.array([r["from"], r["to"]], float)))
        return d

    def fb(self, scale, k=0, octaves=5):
        return fbm(self.X / scale, self.Z / scale, self.seed + 101 * k, octaves)

    def hill(self, c, r, h):
        return h * smoothstep(r, r * 0.25, self.g.dist(c))

    def build(self):
        self.P = self.protect()
        recipe = RECIPES[self.stem]
        self.border = recipe.get("border", (60.0, 18.0))
        self.bridge_model = recipe.get("bridge", "cf_bridge_stone")
        self.H = recipe["base"](self)
        if self.level is not None:
            self.setup_water()
            self.shape_valleys()
        self.flatten(blend=True)
        self.make_roads()
        self.grade_roads()
        if self.level is not None:
            self.carve_water()
        if "after" in recipe:
            recipe["after"](self)
        self.flatten(blend=False)
        self.raise_border()
        if self.level is not None:
            self.find_bridges()
        self.slope = self.g.slope_deg(self.H)
        self.blocked = self.blocked_field()
        return self

    # Water

    def setup_water(self):
        w = self.zone["water"]
        for k, r in enumerate(w.get("rivers", [])):
            pts = densify(r["points"], 8.0)
            hw = r["widthM"] / 2.0
            s = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])
            tan = np.gradient(pts, axis=0)
            tan /= np.maximum(np.linalg.norm(tan, axis=1, keepdims=True), 1e-6)
            wig = fbm(s / 90.0, np.full_like(s, 5.0 + k), self.seed + 57, 3)
            pts = pts + np.stack([-tan[:, 1], tan[:, 0]], axis=1) * (9.0 * wig)[:, None]
            pts = self.repel(pts, hw)
            self.rivers.append({"pts": densify(pts, 4.0), "hw": hw})
        for k, lk in enumerate(w.get("lakes", [])):
            r = lk["radiusM"]
            shore = self.g.dist(lk["center"]) - r * (1.0 + 0.22 * self.fb(r * 0.9, 60 + k, 3))
            self.lakes.append({"c": lk["center"], "r": r, "frozen": lk.get("frozen", False), "sd": shore})
        if "moat" in w:
            m = w["moat"]
            self.moats.append({"c": m["center"], "r": m["radiusM"], "hw": m["widthM"] / 2.0})
        for label, p in self.points:
            for lk in self.lakes:
                if not lk["frozen"] and float(self.g.sample(lk["sd"], p[0], p[1])) < 4:
                    self.islands.append({"c": p, "r": 26.0, "label": label})
        self.sd = self.water_sd()

    def repel(self, pts, hw):
        obstacles = [(f["center"], self.flat_radius(f) + hw + 14.0) for f in self.flats]
        obstacles += [(p, hw + 14.0) for _, p in self.points]
        pts = pts.copy()
        for _ in range(6):
            for c, r in obstacles:
                d = pts - np.asarray(c, float)
                ln = np.linalg.norm(d, axis=1)
                inside = (ln < r) & (ln > 1e-6)
                pts[inside] = np.asarray(c, float) + d[inside] / ln[inside, None] * r
            pts = smooth_polyline(pts, 3)
        return pts

    def water_sd(self):
        sd = np.full_like(self.X, np.inf)
        for r in self.rivers:
            sd = np.minimum(sd, polyline_dist(self.X, self.Z, r["pts"]) - r["hw"])
        for lk in self.lakes:
            sd = np.minimum(sd, lk["sd"])
        for m in self.moats:
            sd = np.minimum(sd, np.abs(self.g.dist(m["c"]) - m["r"]) - m["hw"])
        return np.minimum(sd, 1e6)

    def shape_valleys(self):
        sd = self.sd
        target = self.level + 1.0 + 0.12 * np.maximum(sd, 0.0)
        w = smoothstep(160.0, 20.0, sd)
        self.H = np.where(sd < 160.0, self.H * (1 - w) + np.minimum(self.H, target) * w, self.H)

    def carve_water(self):
        sd = self.sd
        lvl = self.level
        dry = sd >= 0
        self.H = np.where(dry, np.maximum(self.H, lvl + SHORE_RISE + 0.05 * np.minimum(sd, 20.0)), self.H)
        depth = np.full_like(self.H, 2.4)
        for lk in self.lakes:
            depth = np.where(lk["sd"] < 2, 4.5, depth)
        bed = lvl - 0.4 - depth * smoothstep(0.0, 10.0, -sd)
        self.H = np.where(~dry, np.minimum(self.H, bed), self.H)
        for lk in self.lakes:
            if lk["frozen"]:
                inside = lk["sd"] < 0
                self.H = np.where(inside, lvl + 0.3, self.H)
                self.frozen |= inside
        for isl in self.islands:
            d = self.g.dist(isl["c"])
            h = lvl + 1.6 - 4.0 * smoothstep(isl["r"] * 0.55, isl["r"], d)
            self.H = np.where(d < isl["r"], np.maximum(self.H, h), self.H)
            self.sd = np.where(d < isl["r"] * 0.7, np.maximum(self.sd, 1.0), self.sd)

    def is_wet(self, p):
        if self.level is None:
            return False
        for lk in self.lakes:
            if lk["frozen"] and float(self.g.sample(lk["sd"], p[0], p[1])) < 0:
                return False
        return float(self.g.sample(self.H, p[0], p[1])) < self.level + 0.2

    # Features and roads

    def flatten(self, blend):
        for f in self.flats:
            rf = self.flat_radius(f)
            d = self.g.dist(f["center"])
            if blend:
                inside = d < f["radiusM"]
                t = float(np.mean(self.H[inside])) if inside.any() else float(self.g.sample(self.H, *f["center"]))
                if self.level is not None:
                    t = max(t, self.level + 2.5)
                t += RECIPES[self.stem].get("lift", {}).get(f["name"], 0.0)
                f["_h"] = t
                r_out = rf + max(35.0, 0.4 * f["radiusM"])
                w = smoothstep(r_out, rf, d)
            else:
                w = (d <= rf + 2.0).astype(float)
            self.H = self.H * (1 - w) + f["_h"] * w

    def make_roads(self):
        rng = np.random.default_rng(self.seed + 7)
        for i, r in enumerate(self.zone.get("roads", [])):
            a, b = np.asarray(r["from"], float), np.asarray(r["to"], float)
            ln = float(np.linalg.norm(b - a))
            pts = densify([a, b], 4.0)
            s = np.linspace(0, ln, len(pts))
            nrm = np.array([-(b - a)[1], (b - a)[0]]) / max(ln, 1e-6)
            amp = min(12.0, 0.035 * ln)
            phase = rng.uniform(0, 100)
            wig = fbm(s / 140.0 + phase, np.full_like(s, i * 3.7), self.seed + 31, 3)
            taper = smoothstep(0, 60, s) * smoothstep(0, 60, ln - s)
            pts = pts + nrm[None, :] * (amp * 2.0 * wig * taper)[:, None]
            self.roads.append(pts)

    def grade_roads(self):
        for pts in self.roads:
            h = self.g.sample(self.H, pts[:, 0], pts[:, 1])
            if self.level is not None:
                wet = self.g.sample(self.sd, pts[:, 0], pts[:, 1]) < 2.0
                if wet.any() and not wet.all():
                    idx = np.arange(len(h))
                    h = np.interp(idx, idx[~wet], h[~wet])
                h = np.maximum(h, self.level + 1.2)
            prof = smooth_1d(h, 10)
            d, s = polyline_dist(self.X, self.Z, pts, with_param=True)
            seg = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])
            target = np.interp(s, seg, prof)
            w = smoothstep(ROAD_FADE, ROAD_CORE, d)
            self.H = self.H * (1 - w) + target * w

    def raise_border(self):
        width, height = self.border
        e = self.g.edge_dist()
        w = smoothstep(width, 0.0, e) * (1 - self.P) * (0.75 + 0.25 * self.fb(90.0, 9, 3))
        if self.level is not None:
            w = w * smoothstep(6.0, 60.0, self.sd)
        self.H = self.H + w * height

    def find_bridges(self):
        runs = []
        for ri, pts in enumerate(self.roads):
            wet = self.g.sample(self.sd, pts[:, 0], pts[:, 1]) < 0.5
            i = 0
            while i < len(pts):
                if not wet[i]:
                    i += 1
                    continue
                j = i
                while j + 1 < len(pts) and wet[j + 1]:
                    j += 1
                entry = pts[i - 1] if i > 0 else None
                exit_ = pts[j + 1] if j + 1 < len(pts) else None
                end = pts[0] if i == 0 else (pts[-1] if j == len(pts) - 1 else None)
                runs.append({"entry": entry, "exit": exit_, "end": end, "road": ri,
                             "dir": pts[min(j + 1, len(pts) - 1)] - pts[max(i - 1, 0)]})
                i = j + 1
        used = set()
        spans = []
        for k, r in enumerate(runs):
            if k in used:
                continue
            if r["entry"] is not None and r["exit"] is not None:
                spans.append((r["entry"], r["exit"]))
                continue
            bank = r["entry"] if r["entry"] is not None else r["exit"]
            partner = None
            for k2, r2 in enumerate(runs):
                if k2 != k and k2 not in used and r2["end"] is not None and r["end"] is not None \
                        and np.linalg.norm(r2["end"] - r["end"]) < 2.0:
                    partner = k2
                    break
            if partner is not None:
                used.add(partner)
                r2 = runs[partner]
                other = r2["entry"] if r2["entry"] is not None else r2["exit"]
                spans.append((bank, other))
            else:
                u = (r["end"] - bank) / max(np.linalg.norm(r["end"] - bank), 1e-6)
                q = r["end"].copy()
                for _ in range(80):
                    q = q + u * 2.0
                    if float(self.g.sample(self.sd, q[0], q[1])) > 1.0:
                        break
                spans.append((bank, q))
            used.add(k)
        spans += [self.island_span(isl) for isl in self.islands]
        for a, b in spans:
            u = (b - a) / max(np.linalg.norm(b - a), 1e-6)
            a2, b2 = a - u * BRIDGE_EXTEND, b + u * BRIDGE_EXTEND
            ha, hb = (float(self.g.sample(self.H, *p)) for p in (a2, b2))
            deck = max(ha, hb, self.level + 1.0) + 0.05
            for end, sign in ((a2, -1.0), (b2, 1.0)):
                d = self.g.dist(end)
                along = ((self.X - end[0]) * u[0] + (self.Z - end[1]) * u[1]) * sign
                zone = (d < 16.0) & (along > -2.0) & (self.sd > 0)
                ramp = deck - 0.04 - 0.14 * np.maximum(d - 1.0, 0.0)
                self.H = np.where(zone, np.maximum(self.H, ramp), self.H)
            self.bridges.append({"a": a2, "b": b2, "deck": deck, "width": 7.0})

    def island_span(self, isl):
        c = np.asarray(isl["c"], float)
        lake = min(self.lakes, key=lambda lk: float(self.g.sample(lk["sd"], c[0], c[1])))
        best = None
        for a in np.linspace(0, 2 * np.pi, 32, endpoint=False):
            u = np.array([np.cos(a), np.sin(a)])
            steps = np.arange(0.0, 400.0, 2.0)
            pts = c + steps[:, None] * u
            h = self.g.sample(self.H, pts[:, 0], pts[:, 1])
            first = int(np.argmax(h < self.level + 0.3))
            out = np.nonzero(self.g.sample(lake["sd"], pts[:, 0], pts[:, 1])[first:] > 2.0)[0]
            if len(out) == 0:
                continue
            last = min(first + int(out[0]) + 1, len(pts) - 1)
            if h[last] < self.level + 0.5:
                continue
            span = steps[last] - steps[first]
            if best is None or span < best[0]:
                best = (span, pts[max(first - 1, 0)], pts[last])
        return best[1], best[2]

    def on_bridge(self, x, z, pad=0.0):
        inside = np.zeros(np.shape(x), dtype=bool)
        for br in self.bridges:
            a, b = br["a"], br["b"]
            u = b - a
            ln = np.linalg.norm(u)
            u = u / ln
            rx, rz = np.asarray(x) - a[0], np.asarray(z) - a[1]
            t = rx * u[0] + rz * u[1]
            n = np.abs(-rx * u[1] + rz * u[0])
            inside |= (t >= -pad) & (t <= ln + pad) & (n <= br["width"] / 2 + pad)
        return inside

    def blocked_field(self):
        if self.floor_sd is not None and self.stem != "zone_082":
            return smoothstep(-2.0, 4.0, self.floor_sd)
        steep = smoothstep(36.0, 44.0, self.slope)
        b = blur(steep, 1.0) * (1 - smoothstep(0.3, 0.6, self.P))
        if self.level is not None:
            b = b * (self.sd > 0)
        return b * (self.pool_sd > 8.0)

    # Indoor floors

    def floor_from_shapes(self, shapes, roads_hw, wobble, warp=0.0):
        sd = np.full_like(self.X, np.inf)
        xw = self.X + warp * self.fb(80.0, 23, 3)
        zw = self.Z + warp * self.fb(80.0, 24, 3)
        for c, r in shapes:
            sd = np.minimum(sd, np.hypot(xw - c[0], zw - c[1]) - r)
        for r in self.zone.get("roads", []):
            pts = np.array([r["from"], r["to"]], float)
            sd = np.minimum(sd, polyline_dist(xw, zw, pts) - roads_hw)
        sd = sd + wobble * self.fb(30.0, 21, 3)
        self.floor_sd = sd
        return sd


# Recipes

def r_021(b):
    r = b.g.dist((512, 512))
    h = 30 + 6 * b.fb(280) + 2.2 * b.fb(70, 1, 4)
    h += 16 * smoothstep(260, 470, r) * (0.55 + 0.45 * b.fb(200, 2))
    h += b.hill((180, 850), 80, 6) + b.hill((880, 170), 70, 3)
    h += 3 * smoothstep(0.2, 0.7, b.fb(160, 3)) * (1 - b.P)
    return h


def r_001(b):
    X, Z = b.X, b.Z
    h = 36 + 6 * b.fb(420) + 2 * b.fb(90, 1, 4)
    xw = X + 60 * b.fb(300, 5, 3)
    zw = Z + 60 * b.fb(300, 6, 3)
    m = fbm(xw / 520, zw / 520, b.seed + 202, 4)
    dcp = b.g.dist((1100, 1100))
    m = m + 0.35 * smoothstep(60, 110, dcp) * smoothstep(260, 190, dcp)
    corridor = smoothstep(28, 70, b.raw_road_dist())
    mask = smoothstep(0.16, 0.2, m) * (1 - b.P) * corridor
    tier = smoothstep(0.36, 0.40, m)
    h += mask * (30 + 5 * b.fb(160, 3) + 14 * tier)
    h += 26 * smoothstep(340, 140, b.g.dist((1500, 1500)))
    h -= 3 * smoothstep(170, 60, b.g.dist((500, 1600)))
    h += b.hill((1650, 450), 160, 5)
    b.mesa = mask
    return h


def r_002(b):
    h = 38 + 14 * b.fb(520) + 4 * b.fb(130, 1, 4)
    h += 16 * smoothstep(0.35, 0.8, ridged(b.X / 700, b.Z / 700, b.seed + 2, 4))
    h -= 9 * smoothstep(150, 95, b.g.dist((550, 550)))
    h += b.hill((400, 1600), 120, 7)
    h -= 5 * smoothstep(130, 70, b.g.dist((1550, 450)))
    return h


def r_011(b):
    h = 44 + 12 * b.fb(340) + 3 * b.fb(80, 1, 4)
    cl = smoothstep(0.64, 0.70, ridged(b.X / 260, b.Z / 260, b.seed + 2, 3))
    cl *= (1 - b.P) * smoothstep(30, 70, b.raw_road_dist()) * smoothstep(110, 260, np.abs(b.Z - 512))
    h += 20 * cl
    h += 7 * smoothstep(160, 95, b.g.dist((512, 512)))
    d = b.g.dist((512, 150)) * (1.0 + 0.12 * b.fb(40, 7, 3))
    dz = (b.Z - 150) / np.maximum(b.g.dist((512, 150)), 1.0)
    opening = smoothstep(0.55, 0.8, dz)
    h += 24 * smoothstep(60, 72, d) * smoothstep(100, 88, d) * (1 - opening)
    return h


def r_030(b):
    h = 24 + 3.5 * b.fb(300) + 1.5 * b.fb(80, 1, 4)
    h += 22 * smoothstep(330, 500, np.abs(b.X - 512)) * (0.6 + 0.4 * b.fb(180, 2))
    h += 10 * smoothstep(700, 1000, b.Z)
    return h


def r_071(b):
    h = 28 + 9 * b.fb(520) + 3 * b.fb(130, 1, 4)
    h += 10 * smoothstep(0.5, 0.85, ridged(b.X / 450, b.Z / 450, b.seed + 2, 3)) * (1 - b.P)
    return h


def r_072(b):
    river = np.array(b.zone["water"]["rivers"][0]["points"], float)
    d = polyline_dist(b.X, b.Z, river)
    return 19 + 0.06 * np.minimum(d, 420) + 7 * b.fb(260) + 2.5 * b.fb(70, 1, 4)


def r_073(b):
    h = 30 + 7 * b.fb(320) + 2 * b.fb(70, 4, 4)
    g = ridged(b.X / 150, b.Z / 150, b.seed + 1, 4)
    h -= 8 * g ** 3 * (1 - b.P)
    h += 24 * np.exp(-((b.X - 512) / 150.0) ** 2) * (0.8 + 0.2 * b.fb(200, 2))
    return h


def r_061(b):
    dl = np.abs(b.X - b.Z) / np.sqrt(2) + 30 * b.fb(220)
    sd = dl - 175.0 + 8.0 * b.fb(40, 3, 3)
    b.floor_sd = sd
    rough = 0.7 + 0.3 * ridged(b.X / 120, b.Z / 120, b.seed + 4, 4)
    return 24 + 3 * b.fb(260, 1) + 38 * smoothstep(0, 45, sd) * rough + 18 * smoothstep(45, 240, sd)


def r_048(b):
    r = b.g.dist((128, 128))
    return 20 + 12 * smoothstep(90, 112, r) + 6 * smoothstep(112, 124, r) + 2 * b.fb(40) * smoothstep(100, 120, r)


def r_032(b):
    shapes = [(f["center"], f["radiusM"]) for f in b.zone["features"]]
    shapes += [(s["center"], s["radiusM"] * 0.8) for s in b.zone["spawnAreas"]]
    sd = b.floor_from_shapes(shapes, 13.0, 4.0, warp=16.0)
    floor = 22 - 7 * smoothstep(360, 425, b.Z) + 1.2 * b.fb(50, 3, 3)
    crags = ridged(b.X / 45, b.Z / 45, b.seed + 5, 4)
    walls = 44 * smoothstep(0, 12, sd) + 14 * crags * smoothstep(4, 24, sd)
    return floor + walls + 6 * b.fb(30, 4, 3) * smoothstep(0, 10, sd)


def r_081(b):
    shapes = [(f["center"], f["radiusM"] + 4) for f in b.zone["features"]]
    shapes += [((128, 120), 34.0)]
    sd = b.floor_from_shapes(shapes, 7.0, 2.0, warp=7.0)
    floor = 20 + 0.02 * b.Z + 0.8 * b.fb(40, 3, 3)
    crags = ridged(b.X / 30, b.Z / 30, b.seed + 5, 4)
    walls = 26 * smoothstep(0, 8, sd) + 8 * crags * smoothstep(3, 14, sd)
    return floor + walls + 4 * b.fb(20, 4, 3) * smoothstep(0, 6, sd)


def r_082(b):
    shapes = [(f["center"], f["radiusM"] + 6) for f in b.zone["features"]]
    shapes += [((128, 120), 48.0), ((128, 175), 30.0), ((128, 70), 30.0)]
    sd = b.floor_from_shapes(shapes, 12.0, 5.0, warp=8.0)
    floor = 20 + 0.8 * b.fb(50, 3, 3)
    return floor + 16 * smoothstep(2, 90, sd) + 5 * b.fb(35, 4, 3) * smoothstep(0, 40, sd)


def after_002(b):
    """A pond on a plateau south of the lake spills over a cliff into it."""
    lvl = b.level
    top = lvl + 18.0
    pond, pond_r, hw = np.array([850.0, 1040.0]), 34.0, 5.0
    edge_z, foot_z = 1128.0, 1142.0
    d0 = b.g.dist(pond)
    near = np.abs(b.X - pond[0]) < 110
    plateau = top + 1.6 - 0.24 * np.maximum(d0 - 80.0, 0.0) - 60.0 * smoothstep(edge_z, foot_z, b.Z) * near
    b.H = np.where(d0 < 170, np.maximum(b.H, plateau), b.H)
    upper = polyline_dist(b.X, b.Z, np.array([[pond[0], pond[1]], [pond[0], edge_z + 4]]))
    col = np.array([b.g.sample(b.sd, pond[0], z) for z in np.arange(foot_z, 1400.0, 2.0)])
    shore = foot_z + 2.0 * int(np.argmax(col < -3.0))
    lower = polyline_dist(b.X, b.Z, np.array([[pond[0], foot_z - 4], [pond[0], shore]]))
    pool_sd = np.minimum(d0 - pond_r, np.where(b.Z < edge_z + 2, upper - hw, 1e6))
    b.H = np.where(pool_sd < 0, np.minimum(b.H, top - 0.4 - 2.0 * smoothstep(0, 8, -pool_sd)), b.H)
    fall = (upper < hw) & (b.Z >= edge_z) & (b.Z <= foot_z + 2)
    b.H = np.where(fall, np.minimum(b.H, top - 0.5 - (top - lvl) * smoothstep(edge_z, foot_z, b.Z)), b.H)
    low = lower - hw
    b.H = np.where(low < 0, np.minimum(b.H, lvl - 0.4 - 1.2 * smoothstep(0, 4, -low)), b.H)
    b.H = np.where((low >= 0) & (low < 12) & (b.Z > foot_z), np.maximum(b.H, lvl + 0.5), b.H)
    b.sd = np.minimum(b.sd, low)
    b.pool_sd = pool_sd
    g = np.linspace(-pond_r - 8, pond_r + 8, 3)
    fall_rows = ((edge_z + 1, top), ((edge_z + foot_z) / 2, (top + lvl) / 2 + 1.5), (foot_z, lvl))
    b.falls.append((pond[0], lvl, foot_z + 2.0))
    b.extra_water += [
        ("cf_pond", 3, 3, top, [(pond[0] + x, pond[1] + z, top) for z in g for x in g]),
        ("cf_river", 2, 2, top, [(pond[0] + x, z, top) for z in (pond[1], edge_z + 1) for x in (-hw - 3, hw + 3)]),
        ("cf_river", 2, 3, top, [(pond[0] + x, z, y) for z, y in fall_rows for x in (-hw - 1, hw + 1)]),
        ("cf_river", 2, 2, lvl, [(pond[0] + x, z, lvl) for z in (foot_z - 2, shore + 12) for x in (-hw - 4, hw + 4)]),
    ]


def after_030(b):
    castle = next(f for f in b.flats if f["name"] == "delos_castle")
    d = b.g.dist(castle["center"])
    inner = castle["_h"]
    ramp = inner - 0.25 * np.maximum(d - (castle["radiusM"] + WALL_MARGIN), 0)
    b.H = np.where((d < 113) & (b.sd > 0), np.maximum(b.H, ramp), b.H)


RECIPES = {
    "zone_021": {"base": r_021, "border": (70.0, 18.0)},
    "zone_001": {"base": r_001, "border": (90.0, 26.0)},
    "zone_002": {"base": r_002, "border": (90.0, 24.0), "bridge": "cf_bridge_wood", "after": after_002},
    "zone_011": {"base": r_011, "border": (70.0, 26.0)},
    "zone_030": {"base": r_030, "border": (60.0, 20.0), "lift": {"delos_castle": 6.0}, "after": after_030},
    "zone_032": {"base": r_032, "border": (12.0, 20.0)},
    "zone_071": {"base": r_071, "border": (90.0, 20.0)},
    "zone_072": {"base": r_072, "border": (70.0, 22.0), "bridge": "cf_bridge_wood"},
    "zone_073": {"base": r_073, "border": (70.0, 22.0)},
    "zone_048": {"base": r_048, "border": (16.0, 10.0)},
    "zone_081": {"base": r_081, "border": (8.0, 16.0)},
    "zone_082": {"base": r_082, "border": (24.0, 14.0)},
    "zone_061": {"base": r_061, "border": (50.0, 20.0)},
}
