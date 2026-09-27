"""Ground painting for Moradon: per-vertex layer weights, the Terrain3D control map and the colour map."""
import numpy as np

from terrain3d.field import blur, polygon_sd, smoothstep
from terrain3d.moradon import L, LAYERS

BASE_SHIFT, OVERLAY_SHIFT, BLEND_SHIFT, ANGLE_SHIFT = 27, 22, 14, 10
ANGLE_STEPS = 16

WOODS = [((300, 720), 125), ((300, 300), 120), ((110, 960), 170), ((60, 390), 105), ((905, 900), 140),
         ((940, 300), 100), ((640, 820), 40), ((420, 170), 45), ((830, 430), 48), ((600, 240), 36), ((175, 610), 44),
         ((860, 60), 80), ((60, 60), 95)]
FIELD_JITTER = 6.0

FIELDS = [((395, 640), 84, 52, 12), ((400, 385), 76, 56, -9), ((615, 395), 46, 40, 28), ((640, 650), 44, 34, -20),
          ((815, 640), 80, 46, 8), ((800, 300), 60, 40, -14), ((230, 470), 60, 40, 4), ((250, 560), 54, 36, -6)]
STRIP = 9.0


def field_shapes():
    out = []
    rng = np.random.default_rng(len(FIELDS) * 7919)
    for (cx, cz), w, d, deg in FIELDS:
        a = np.radians(deg)
        u = np.array([np.cos(a), np.sin(a)])
        v = np.array([-u[1], u[0]])
        c = np.array([cx, cz], float)
        poly = [c - u * w / 2 - v * d / 2, c + u * w / 2 - v * d / 2, c + u * w / 2 + v * d / 2,
                c - u * w / 2 + v * d / 2]
        poly = [p + rng.uniform(-FIELD_JITTER, FIELD_JITTER, 2) for p in poly]
        out.append({"poly": [p.tolist() for p in poly], "u": u, "v": v, "c": c, "deg": deg})
    return out


class Painter:
    def __init__(self, m):
        self.m = m
        self.g = m.g
        self.H = m.H
        self.w = np.zeros((len(LAYERS),) + m.H.shape, dtype=np.float32)
        self.angle = np.zeros(m.H.shape, dtype=np.uint32)
        self.s = m.seed + 500

    def fb(self, scale, k, octaves=4):
        return self.g.fb(scale, self.s + k, octaves)

    def paint(self, name, alpha):
        a = np.clip(alpha, 0.0, 1.0).astype(np.float32)
        self.w *= (1.0 - a)[None]
        self.w[L[name]] += a

    def woods(self):
        g = self.g
        wm = np.zeros(self.H.shape)
        for c, r in WOODS:
            d = g.dist(c) + 28.0 * self.fb(70.0, 1, 3)
            wm = np.maximum(wm, smoothstep(r, r * 0.72, d))
        m = self.m
        wm *= smoothstep(8.0, 20.0, np.where(np.isfinite(m.road_d), m.road_d, 1e6))
        wm *= smoothstep(6.0, 24.0, np.where(np.isfinite(m.river_sd), m.river_sd, 1e6))
        wm *= smoothstep(40.0, 80.0, m.city_sd)
        for f in field_shapes():
            wm *= smoothstep(4.0, 18.0, polygon_sd(g, f["poly"]))
        self.woods_mask = wm
        return wm

    def run(self):
        m, g, H = self.m, self.g, self.H
        slope = m.slope
        self.w[L["grass_lush"]] = 1.0
        self.paint("grass_dark", smoothstep(-0.2, 0.3, self.fb(170.0, 2)) * 0.8)
        self.paint("grass_dark", smoothstep(0.05, 0.35, self.fb(28.0, 26, 3)) * 0.55)
        self.paint("grass_lush", smoothstep(0.2, 0.45, self.fb(13.0, 27, 3)) * 0.5)
        meadow = smoothstep(0.1, 0.4, self.fb(85.0, 3)) * smoothstep(-0.1, 0.25, self.fb(30.0, 4))
        self.paint("meadow", meadow * 0.5)
        self.paint("grass_dark", smoothstep(0.3, 0.5, self.fb(7.0, 28, 2)) * 0.35)
        dry = smoothstep(0.55, 0.85, (H - H.min()) / (H.max() - H.min()) + 0.15 * self.fb(60.0, 5))
        self.paint("meadow", dry * 0.3)

        wm = self.woods()
        self.paint("grass_dark", smoothstep(0.1, 0.5, wm) * 0.8)
        self.paint("forest_floor", smoothstep(0.55, 0.9, wm + 0.25 * self.fb(14.0, 6, 3)) * 0.9)
        self.paint("grass_dark", wm * smoothstep(0.25, 0.5, self.fb(21.0, 7, 3)) * 0.55)

        self.fields()
        self.city()
        self.roads()
        self.river()
        rock = smoothstep(25.0, 36.0, slope + 6.0 * self.fb(9.0, 8, 2))
        outcrop = smoothstep(0.62, 0.8, g.rg(55.0, self.s + 9, 4)) * smoothstep(34.0, 40.0, H) * \
            smoothstep(0.0, 0.3, self.fb(20.0, 10, 3))
        self.paint("rock", np.maximum(rock, outcrop))
        self.ruins()
        return self

    def fields(self):
        g, m = self.g, self.m
        fields = np.zeros(self.H.shape)
        road = np.where(np.isfinite(m.road_d), m.road_d, 1e6)
        for f in field_shapes():
            sd = polygon_sd(g, f["poly"]) + 1.5 * self.fb(9.0, 11, 2)
            inside = smoothstep(1.2, -1.2, sd) * smoothstep(ROAD_CLEAR, ROAD_CLEAR + 3.0, road)
            along = (g.X - f["c"][0]) * f["v"][0] + (g.Z - f["c"][1]) * f["v"][1]
            strip = np.floor(along / STRIP).astype(int)
            fallow = (np.abs(strip * 7 + int(f["deg"])) % 5 == 0)
            self.paint("field", inside * (~fallow) * (0.85 + 0.15 * smoothstep(-0.3, 0.3, self.fb(11.0, 29, 2))))
            self.paint("grass_dark", inside * fallow * 0.9)
            hedge = smoothstep(4.0, 1.5, np.abs(sd - 2.5)) * (sd > 0)
            self.paint("grass_dark", hedge * 0.8)
            steps = int(round((f["deg"] % 180) / (360.0 / ANGLE_STEPS))) % ANGLE_STEPS
            self.angle = np.where(inside > 0.5, np.uint32(steps), self.angle)
            fields = np.maximum(fields, inside)
        self.fields_mask = fields

    def city(self):
        g, m = self.g, self.m
        sd = m.city_sd
        yard = smoothstep(6.0, -2.0, sd)
        self.paint("dirt_path", yard * smoothstep(0.0, 0.4, self.fb(14.0, 12, 3)) * 0.6)
        self.paint("grass_dark", yard * smoothstep(0.25, 0.55, self.fb(22.0, 13, 3)) * 0.7)
        band = smoothstep(9.0, 2.0, np.abs(sd - 4.0)) * (sd > 0)
        self.paint("dirt_path", band * smoothstep(-0.3, 0.2, self.fb(8.0, 14, 2)) * 0.6)
        surfaces = m.city["surfaces"]
        if not surfaces:
            c = np.asarray(m.city["center"], float)
            surfaces = [{"surface": "cobble", "polygon": strip(at, c, DEFAULT_STREET)} for at, _ in m.city["gates"].values()]
            surfaces.append({"surface": "paving", "polygon": circle(c, DEFAULT_SQUARE)})
        for a in surfaces:
            surf = surface(a["surface"])
            if surf is None:
                continue
            asd = polygon_sd(g, a["polygon"]) + 0.6 * self.fb(5.0, 15, 2)
            self.paint(surf, smoothstep(SURFACE_EDGE, -SURFACE_EDGE, asd))

    def roads(self):
        m = self.m
        d = np.where(np.isfinite(m.road_d), m.road_d, 1e6)
        jag = 0.7 * self.fb(9.0, 17, 2) + 0.3 * self.fb(3.0, 18, 2)
        outside = smoothstep(-4.0, 4.0, m.city_sd)
        self.paint("grass_dark", smoothstep(5.5, 3.2, d + jag) * outside * 0.5)
        self.paint("dirt_path", smoothstep(3.6, 2.2, d + jag) * outside)
        puddle = smoothstep(0.35, 0.6, self.fb(14.0, 19, 3)) * smoothstep(2.4, 1.0, d)
        self.paint("mud", puddle * outside * 0.8)

    def river(self):
        m, H = self.m, self.H
        lvl = m.level
        sd = np.where(np.isfinite(m.river_sd), m.river_sd, 1e6)
        wet = smoothstep(lvl + 0.1, lvl - 0.3, H)
        self.paint("riverbed", wet)
        self.paint("mud", wet * smoothstep(lvl - 0.9, lvl - 1.8, H) * 0.85)
        damp = smoothstep(14.0, 3.0, sd) * (1 - wet)
        self.paint("grass_dark", damp * 0.5)
        self.paint("mud", damp * smoothstep(0.35, 0.55, self.fb(8.0, 24, 2)) * 0.5)
        bar = m.bar
        reach = 3.0 + 3.0 * bar + 1.5 * self.fb(15.0, 20, 3)
        shore = smoothstep(reach, reach - 2.5, sd) * (1 - wet)
        self.paint("mud", shore * smoothstep(-0.25, 0.2, self.fb(19.0, 22, 3)) * (1 - bar) * 0.9)
        self.paint("sand", shore * smoothstep(0.0, 0.35, self.fb(12.0, 21, 3)) * 0.85)
        self.paint("riverbed", shore * np.maximum(bar, smoothstep(0.3, 0.55, self.fb(6.0, 23, 2))) * 0.9)

    def ruins(self):
        g = self.g
        for f in self.m.zone["features"]:
            if f["kind"] != "ruins":
                continue
            d = g.dist(f["center"]) + 8.0 * self.fb(12.0, 24, 3)
            r = f.get("radiusM", 30.0)
            self.paint("dirt_path", smoothstep(r * 0.6, r * 0.2, d) * 0.7)
            self.paint("rock", smoothstep(r * 0.5, r * 0.1, d) * smoothstep(0.1, 0.5, self.fb(6.0, 25, 2)) * 0.8)

    def control(self):
        w = self.w
        order = np.argsort(-w, axis=0)
        first, second = order[0], order[1]
        w1 = np.take_along_axis(w, first[None], axis=0)[0]
        w2 = np.take_along_axis(w, second[None], axis=0)[0]
        blend = np.clip(np.round(w2 / np.maximum(w1 + w2, 1e-6) * 255.0), 0, 255).astype(np.uint32)
        ctrl = (first.astype(np.uint32) << BASE_SHIFT) | (second.astype(np.uint32) << OVERLAY_SHIFT) | \
            (blend << BLEND_SHIFT) | (self.angle << ANGLE_SHIFT)
        return ctrl.astype("<u4"), first, second, blend

    def colors(self):
        m, H = self.m, self.H
        rgb = np.full(H.shape + (3,), COLOR_BASE)
        macro = 1.0 + 0.07 * self.fb(140.0, 30, 4) + 0.06 * self.fb(35.0, 31, 3) + 0.05 * self.fb(9.0, 33, 2)
        rgb *= macro[..., None]
        straw = smoothstep(0.05, 0.45, self.fb(55.0, 34, 3))
        rgb *= (1.0 + straw[..., None] * np.array([0.07, 0.03, -0.1]))
        hn = (H - H.min()) / max(H.max() - H.min(), 1e-6)
        dry = smoothstep(0.35, 0.9, hn + 0.25 * self.fb(90.0, 32, 3))
        rgb *= (1.0 + dry[..., None] * np.array([0.06, 0.02, -0.08]))
        sd = np.where(np.isfinite(m.river_sd), m.river_sd, 1e6)
        near = smoothstep(60.0, 5.0, sd)
        rgb *= (1.0 - near[..., None] * np.array([0.08, 0.02, 0.06]))
        rgb *= (1.0 - 0.18 * blur(self.woods_mask, 6.0))[..., None]
        depth = np.maximum(m.level - H, 0.0)
        rgb *= (1.0 - 0.45 * smoothstep(0.0, 2.5, depth))[..., None]
        rough = 0.5 - 0.18 * smoothstep(6.0, 0.0, sd) - 0.1 * self.w[L["mud"]]
        out = np.dstack([np.clip(rgb, 0, 1) * 255.0, rough * 255.0])
        return np.clip(np.round(out), 0, 255).astype(np.uint8)


ROAD_CLEAR = 6.0
COLOR_BASE = 0.93
SURFACE_EDGE = 0.9
DEFAULT_STREET = 6.0
DEFAULT_SQUARE = 32.0


def strip(a, b, width):
    a, b = np.asarray(a, float), np.asarray(b, float)
    d = (b - a) / max(np.linalg.norm(b - a), 1e-6)
    n = np.array([-d[1], d[0]]) * width / 2
    return [(a - n).tolist(), (b - n).tolist(), (b + n).tolist(), (a + n).tolist()]


def circle(c, r, n=40):
    a = np.linspace(0, 2 * np.pi, n, endpoint=False)
    return [[float(c[0] + r * np.cos(t)), float(c[1] + r * np.sin(t))] for t in a]


def surface(name):
    return {"cobble": "cobble", "cobblestone": "cobble", "street": "cobble", "paving": "paving", "plaza": "paving",
            "paved": "paving", "dirt": "dirt_path", "lane": "dirt_path", "path": "dirt_path", "mud": "mud",
            "garden": "grass_dark", "grass": "grass_lush", "field": "field", "gravel": "riverbed",
            "sand": "sand"}.get(str(name).lower())
