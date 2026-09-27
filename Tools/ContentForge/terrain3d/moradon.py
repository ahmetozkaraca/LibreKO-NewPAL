"""Moradon (zone 21) at 1 m: rolling countryside, the walled city on a gentle rise, the river valley on the east
with two bridges, graded and slightly sunken roads, fields, woods and low hills at the edges.

Everything is a function of zone metres so the same shapes continue into the apron around the map.
"""
import zlib
from types import SimpleNamespace

import numpy as np

from city import cityground
from terrain3d.field import Grid, arc, catmull, densify, polygon_sd, polyline_field, smooth_1d, smoothstep


STEM = "zone_021"
CELL = 1.0
APRON_CELL = 8.0
APRON_MARGIN = 512.0
APRON_BLEND = 24.0

LAYERS = ["grass_lush", "grass_dark", "meadow", "forest_floor", "dirt_path", "mud", "cobble", "paving", "rock",
          "riverbed", "sand", "field"]
L = {n: i for i, n in enumerate(LAYERS)}

RIVER_HALF = 14.0
RIVER_BRIDGE_HALF = 11.5
RIVER_DEPTH = 2.4
BRIDGE_DECK_RISE = 2.6
BRIDGE_PAD = 5.0
BRIDGE_WIDTH = 7.0
ROAD_HALF = 3.0
LANE_HALF = 1.8
ROAD_SHOULDER = 7.0
ROAD_SINK = 0.22
CITY_MARGIN = 26.0
CITY_WALL_PAD = 6.0
DEFAULT_CITY = (120.0, 100.0)
GATE_REACH = 40.0


def seed():
    return zlib.crc32(STEM.encode()) & 0xFFFF


class Moradon:
    def __init__(self, zone):
        self.zone = zone
        self.size = float(zone["sizeM"])
        self.level = float(zone["water"]["level"])
        self.seed = seed()
        self.g = Grid(self.size, CELL)
        self.city = self.load_city()
        self.river = self.make_river()
        self.bridges = self.make_bridges()
        self.roads = self.make_roads()

    # Layout inputs

    def load_city(self):
        """The city agent's layout when there is one, else a plain walled square on the design's town."""
        self.layout = cityground.load(STEM)
        if self.layout:
            lay = self.layout
            return {"center": lay["ground"]["plane"]["origin"], "walls": lay["walls"]["polygon"],
                    "gates": {g["name"]: (g["at"], g["out"]) for g in lay["gates"]}, "surfaces": lay["surfaces"]}
        town = next(f for f in self.zone["features"] if f["kind"] == "town")
        c = np.asarray(town["center"], float)
        hx, hz = DEFAULT_CITY
        return {"center": c.tolist(),
                "walls": [[c[0] - hx, c[1] - hz], [c[0] + hx, c[1] - hz], [c[0] + hx, c[1] + hz], [c[0] - hx, c[1] + hz]],
                "gates": {"north": ([c[0], c[1] + hz], [0.0, 1.0]), "south": ([c[0], c[1] - hz], [0.0, -1.0]),
                          "west": ([c[0] - hx, c[1]], [-1.0, 0.0]), "east": ([c[0] + hx, c[1]], [1.0, 0.0])},
                "surfaces": []}

    def must_walk(self):
        z = self.zone
        pts = [p for p in z.get("npcSpots", {}).values()]
        for key in ("arrivals", "start", "respawn"):
            pts += list(z.get(key, {}).values())
        pts += [g["at"] for g in z.get("gates", [])]
        pts += [s["center"] for s in z.get("spawnAreas", [])]
        return [np.asarray(p, float) for p in pts]

    # River and crossings

    def make_river(self):
        r = self.zone["water"]["rivers"][0]
        ctrl = np.asarray(r["points"], float)
        ctrl = np.vstack([ctrl[0] + (ctrl[0] - ctrl[1]) * 0.8, ctrl, ctrl[-1] + (ctrl[-1] - ctrl[-2]) * 0.8])
        pts = catmull(ctrl, 4.0)
        s = arc(pts)
        tan = np.gradient(pts, axis=0)
        tan /= np.maximum(np.linalg.norm(tan, axis=1, keepdims=True), 1e-6)
        nrm = np.stack([-tan[:, 1], tan[:, 0]], axis=1)
        rng = np.random.default_rng(self.seed + 11)
        phase = rng.uniform(0, 100, 3)
        wig = 11.0 * np.sin(s / 95.0 + phase[0]) + 5.0 * np.sin(s / 41.0 + phase[1])
        pin = np.ones_like(s)
        for f in self.zone["features"]:
            if f["kind"] == "bridge":
                d = np.linalg.norm(pts - np.asarray(f["center"], float), axis=1)
                pin = np.minimum(pin, smoothstep(18.0, 70.0, d))
        pts = pts + nrm * (wig * pin)[:, None]
        for f in self.zone["features"]:
            if f["kind"] == "bridge":
                c = np.asarray(f["center"], float)
                k = int(np.argmin(np.linalg.norm(pts - c, axis=1)))
                shift = c - pts[k]
                d = np.linalg.norm(pts - c, axis=1)
                pts = pts + shift[None, :] * smoothstep(80.0, 0.0, d)[:, None]
        pts = densify(pts, 3.0)
        s = arc(pts)
        half = RIVER_HALF + 2.5 * np.sin(s / 57.0 + phase[2]) + 1.5 * np.sin(s / 23.0)
        for f in self.zone["features"]:
            if f["kind"] == "bridge":
                d = np.linalg.norm(pts - np.asarray(f["center"], float), axis=1)
                half = half + (RIVER_BRIDGE_HALF - half) * smoothstep(45.0, 10.0, d)
        tan = np.gradient(pts, axis=0)
        tan /= np.maximum(np.linalg.norm(tan, axis=1, keepdims=True), 1e-6)
        curv = np.gradient(np.arctan2(tan[:, 1], tan[:, 0]))
        curv = smooth_1d(np.unwrap(curv), 6)
        return {"pts": pts, "half": half, "curv": curv}

    def river_fields(self, g, reach):
        r = self.river
        pts = r["pts"]
        d, s, half = polyline_field(g, pts, reach, r["half"])
        _, _, curv = polyline_field(g, pts, reach, r["curv"])
        k = np.clip(np.searchsorted(arc(pts), s), 1, len(pts) - 1)
        a, b = pts[k - 1], pts[k]
        cross = (b[..., 0] - a[..., 0]) * (g.Z - a[..., 1]) - (b[..., 1] - a[..., 1]) * (g.X - a[..., 0])
        fin = np.isfinite(d)
        return np.where(fin, d - half, np.inf), np.where(fin, curv * np.sign(cross), 0.0), s

    def make_bridges(self):
        out = []
        pts = self.river["pts"]
        for f in self.zone["features"]:
            if f["kind"] != "bridge":
                continue
            c = np.asarray(f["center"], float)
            k = int(np.argmin(np.linalg.norm(pts - c, axis=1)))
            t = pts[min(k + 2, len(pts) - 1)] - pts[max(k - 2, 0)]
            t /= np.linalg.norm(t)
            u = np.array([t[1], -t[0]])
            if u[0] < 0:
                u = -u
            half = float(self.river["half"][k])
            span = 2 * (half + BRIDGE_PAD)
            out.append({"name": f["name"], "c": c, "u": u, "a": c - u * span / 2, "b": c + u * span / 2,
                        "deck": self.level + BRIDGE_DECK_RISE, "span": span, "width": BRIDGE_WIDTH})
        return out

    # Roads

    def make_roads(self):
        roads = []
        for k, r in enumerate(self.zone["roads"]):
            a, b = np.asarray(r["from"], float), np.asarray(r["to"], float)
            ctrl = [a]
            start = self.bridge_at(a)
            gate = self.gate_near(a)
            if start is not None:
                ctrl = [start["b"] + start["u"] * 1.0, start["b"] + start["u"] * 28.0]
            elif gate is not None:
                ctrl = [gate[0], gate[0] + gate[1] * 28.0]
            end = self.bridge_at(b)
            tail = [end["a"] - end["u"] * 28.0, end["a"] - end["u"] * 1.0] if end is not None else [b]
            ln = float(np.linalg.norm(tail[0] - ctrl[-1]))
            steps = max(1, int(ln // 140.0))
            d = (tail[0] - ctrl[-1]) / max(ln, 1e-6)
            n = np.array([-d[1], d[0]])
            rng = np.random.default_rng(self.seed + 97 * (k + 1))
            first = ctrl[-1].copy()
            for i in range(1, steps + 1):
                t = i / (steps + 1)
                ctrl.append(first + (tail[0] - first) * t + n * rng.uniform(-14.0, 14.0) * min(1.0, ln / 250.0))
            ctrl += tail
            roads.append({"pts": densify(chaikin(np.asarray(ctrl), 5), 2.0), "half": ROAD_HALF, "main": True})
        return roads

    def bridge_at(self, p):
        for b in self.bridges:
            if np.linalg.norm(b["c"] - p) < 1.0:
                return b
        return None

    def gate_near(self, p):
        for at, out in self.city["gates"].values():
            at = np.asarray(at, float)
            if np.linalg.norm(at - p) < GATE_REACH:
                return at, np.asarray(out, float)
        return None

    # Heights

    def landscape(self, g, detail=True):
        s = self.seed
        h = 25.0 + 4.5 * g.fb(430.0, s + 1, 4) + 2.0 * g.fb(160.0, s + 2, 4) + 0.55 * g.fb(47.0, s + 3, 3)
        if detail:
            h += 0.14 * g.fb(11.0, s + 4, 2) + 0.035 * g.fb(3.1, s + 5, 2)
        c = np.asarray(self.city["center"], float)
        rc = np.hypot((g.X - c[0]) / 1.2, g.Z - c[1])
        h += 6.5 * smoothstep(380.0, 110.0, rc)
        edge = np.minimum(np.minimum(g.X, self.size - g.X), np.minimum(g.Z, self.size - g.Z))
        east = smoothstep(self.size * 0.72, self.size * 0.95, g.X)
        ridge = g.rg(140.0, s + 6, 4 if detail else 2)
        rise = smoothstep(190.0, -80.0, edge) * (0.55 + 0.45 * g.fb(120.0, s + 7, 3))
        h += rise * (16.0 + 10.0 * ridge) * (1.0 - 0.35 * east)
        h += smoothstep(-40.0, -480.0, edge) * (16.0 + 14.0 * g.fb(260.0, s + 8, 3))
        for p, r, top in (((180.0, 850.0), 150.0, 11.0), ((512.0, 950.0), 170.0, 7.0), ((512.0, 80.0), 170.0, 8.0),
                          ((880.0, 170.0), 110.0, 6.0), ((905.0, 880.0), 150.0, 9.0)):
            d = g.dist(p)
            h += top * smoothstep(r, r * 0.2, d)
        return h

    def build(self):
        g = self.g
        H = self.landscape(g)
        sd, bend_side, _ = self.river_fields(g, 240.0)
        self.river_sd = sd
        H = self.valley(g, H, sd)
        H = self.city_rise(g, H)
        H = self.grade_roads(g, H)
        H = self.carve_river(g, H, sd, bend_side)
        H = self.bridge_ramps(g, H)
        H = self.city_pads(g, H)
        self.H = np.round(H * 64.0) / 64.0
        self.slope = g.slope_deg(self.H)
        return self

    def valley(self, g, H, sd):
        sdp = np.where(np.isfinite(sd), np.maximum(sd, 0.0), 1e6)
        floor = self.level + 1.25 + 0.035 * sdp + 0.00018 * sdp * sdp
        w = smoothstep(230.0, 30.0, sdp)
        return H * (1 - w) + np.minimum(H, floor) * w

    def city_poly(self):
        return np.asarray(self.city["walls"], float)

    def city_rise(self, g, H):
        sd = polygon_sd(g, self.city_poly())
        self.city_sd = sd
        self.plateau = float(np.mean(H[sd < 0]))
        if self.layout:
            ground = self.layout["ground"]
            inside = polygon_sd(g, ground["applyInside"])
            w = 1.0 - smoothstep(ground["matchOutsideM"], ground["matchOutsideM"] + ground["blendM"], inside)
            self.plateau = float(ground["plane"]["y"])
            return H * (1 - w) + cityground.plane(ground, g.X, g.Z) * w
        c = np.asarray(self.city["center"], float)
        tilt = 0.012 * (g.Z - c[1]) - 0.006 * (g.X - c[0])
        target = self.plateau + tilt + 0.25 * g.fb(60.0, self.seed + 21, 3)
        w = smoothstep(CITY_MARGIN + 40.0, CITY_WALL_PAD, sd)
        return H * (1 - w) + target * w

    def city_pads(self, g, H):
        if not self.layout:
            return H
        for pad in self.layout["ground"]["pads"]:
            poly = np.asarray(pad["polygon"], float)
            rs, cs = g.window(poly[:, 0].min() - 1, poly[:, 0].max() + 1, poly[:, 1].min() - 1, poly[:, 1].max() + 1)
            inside = polygon_sd(SimpleNamespace(X=g.X[rs, cs], Z=g.Z[rs, cs]), poly) < 0
            H[rs, cs] = np.where(inside, np.minimum(H[rs, cs], pad["y"]), H[rs, cs])
        return H

    def grade_roads(self, g, H):
        self.road_d = np.full(H.shape, np.inf)
        for r in self.roads:
            pts = r["pts"]
            prof = g.sample(H, pts[:, 0], pts[:, 1])
            wet = g.sample(np.where(np.isfinite(self.river_sd), self.river_sd, 1e6), pts[:, 0], pts[:, 1]) < 8.0
            if wet.any() and not wet.all():
                idx = np.arange(len(prof))
                prof = np.interp(idx, idx[~wet], prof[~wet])
            prof = np.maximum(smooth_1d(prof, 14), self.level + 1.4)
            reach = r["half"] + ROAD_SHOULDER + 2.0
            d, _, target = polyline_field(g, pts, reach, prof)
            fin = np.isfinite(d)
            w = np.where(fin, smoothstep(r["half"] + ROAD_SHOULDER, r["half"] + 0.5, np.where(fin, d, 1e6)), 0.0)
            sink = ROAD_SINK * np.where(fin, smoothstep(r["half"] + 1.2, r["half"] - 0.6, np.where(fin, d, 1e6)), 0.0)
            ruts = 0.05 * np.where(fin, np.exp(-((np.where(fin, d, 1e6) - 0.85) / 0.35) ** 2), 0.0)
            H = np.where(fin, H * (1 - w) + np.where(fin, target, 0.0) * w - sink - ruts, H)
            self.road_d = np.minimum(self.road_d, d)
        return H

    def carve_river(self, g, H, sd, side):
        lvl = self.level
        fin = np.isfinite(sd)
        sdv = np.where(fin, sd, 1e6)
        inner_bend = np.clip(side * 30.0, -1.0, 1.0)
        bank_w = np.clip(5.0 + 4.0 * g.fb(70.0, self.seed + 31, 3) + 4.0 * inner_bend, 2.0, 12.0)
        self.bar = np.clip(inner_bend, 0.0, 1.0) * smoothstep(-0.1, 0.3, g.fb(45.0, self.seed + 32, 3))
        inner = np.maximum(-sdv, 0.0)
        bed = lvl - 0.25 - RIVER_DEPTH * smoothstep(0.0, 7.0 + 3.0 * self.bar, inner)
        bed += 0.25 * g.fb(9.0, self.seed + 33, 2)
        shore = lvl + 0.15
        top = np.maximum(H, lvl + 0.9)
        t = smoothstep(0.0, bank_w, sdv) ** 0.8
        bank = shore + (top - shore) * t
        H = np.where(fin & (sdv < 0), np.minimum(H, bed), H)
        H = np.where(fin & (sdv >= 0) & (sdv < bank_w), np.minimum(H, bank), H)
        return H

    def bridge_ramps(self, g, H):
        for b in self.bridges:
            for end, sign in ((b["a"], -1.0), (b["b"], 1.0)):
                rel_x, rel_z = g.X - end[0], g.Z - end[1]
                along = (rel_x * b["u"][0] + rel_z * b["u"][1]) * sign
                across = np.abs(-rel_x * b["u"][1] + rel_z * b["u"][0])
                zone = (along > -BRIDGE_PAD) & (along < 34.0) & (across < 12.0)
                ramp = b["deck"] - 0.05 - 0.09 * np.maximum(along, 0.0) - 0.25 * np.maximum(across - 4.0, 0.0)
                H = np.where(zone, np.maximum(H, ramp), H)
        return H

    # Apron

    def apron(self):
        size = self.size + 2 * APRON_MARGIN
        g = Grid(size, APRON_CELL, origin=(-APRON_MARGIN, -APRON_MARGIN))
        H = self.landscape(g, detail=False)
        sd, _, _ = self.river_fields(g, 240.0)
        H = self.valley(g, H, sd)
        fin = np.isfinite(sd)
        H = np.where(fin & (sd < 0), self.level - 1.5, H)
        inside = (g.X >= 0) & (g.X <= self.size) & (g.Z >= 0) & (g.Z <= self.size)
        H = np.where(inside, self.g.sample(self.H, np.clip(g.X, 0, self.size), np.clip(g.Z, 0, self.size)), H)
        return g, H

    # Queries for other steps

    def on_bridge(self, x, z, pad=0.0):
        inside = np.zeros(np.shape(x), dtype=bool)
        for b in self.bridges:
            rx, rz = np.asarray(x) - b["a"][0], np.asarray(z) - b["a"][1]
            t = rx * b["u"][0] + rz * b["u"][1]
            n = np.abs(-rx * b["u"][1] + rz * b["u"][0])
            inside |= (t >= -pad) & (t <= b["span"] + pad) & (n <= b["width"] / 2 + pad)
        return inside


def chaikin(pts, iterations):
    p = np.asarray(pts, dtype=np.float64)
    for _ in range(iterations):
        q = [p[0]]
        for a, b in zip(p[:-1], p[1:]):
            q += [0.75 * a + 0.25 * b, 0.25 * a + 0.75 * b]
        q.append(p[-1])
        p = np.array(q)
    return p
