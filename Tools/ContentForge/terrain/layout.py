"""Built structures: town walls and houses, camps, ruins, bridges, warp stones, arena and dungeon dressing."""
import math

import numpy as np

from props.models import MODELS
from . import design
from .geo import polyline_dist
from .placing import Placements, yaw_along, yaw_facing

STYLE = {
    "zone_001": {"houses": "karus", "wall": "sand", "nation": "karus"},
    "zone_002": {"houses": "elmorad", "wall": "white", "nation": "elmorad"},
    "zone_011": {"houses": "snow", "wall": "stone", "nation": "neutral", "camp": "snow_path"},
}
DEFAULT_STYLE = {"houses": "neutral", "wall": "stone", "nation": "neutral"}
RUIN_STYLE = {"old_watch": "watch", "fallen_chapel": "chapel", "sun_temple": "temple", "bone_field": "graves",
              "moon_shrine": "shrine", "sunken_fort": "fort", "frost_citadel": "citadel", "ice_caves": "ice",
              "broken_fortress": "fortress", "stone_circle": "circle", "ridge_fort": "bandit_fort"}
POINT_CLEAR = 3.0
GATE_HALF = 9.5
WALL_STEP = 12.0
STREET_HW = 4.0


class Layout:
    def __init__(self, hf):
        self.hf = hf
        self.zone = hf.zone
        self.pl = Placements(hf)
        self.style = STYLE.get(hf.stem, DEFAULT_STYLE)
        self.rng = np.random.default_rng(hf.seed + 13)
        self.points = [np.asarray(p, float) for _, p in hf.points]
        self.streets = []
        self.paved = []
        self.fields = []
        self.city = None

    def clear_of_points(self, x, z, r):
        for p in self.points:
            if (p[0] - x) ** 2 + (p[1] - z) ** 2 < (r + POINT_CLEAR) ** 2:
                return False
        return True

    def dry(self, x, z, margin=1.0):
        hf = self.hf
        if hf.level is None:
            return True
        if float(hf.g.sample(hf.sd, x, z)) < margin:
            return False
        return float(hf.g.sample(hf.H, x, z)) > hf.level + 0.3

    def inside_map(self, x, z, margin=20.0):
        s = self.hf.g.size
        return margin < x < s - margin and margin < z < s - margin

    def try_add(self, name, x, z, theta, scale=1.0, clear=None, **kw):
        s = scale if isinstance(scale, (int, float)) else max(scale[0], scale[2])
        r = MODELS[name].radius * s if clear is None else clear
        if not self.inside_map(x, z) or not self.dry(x, z, 1.0 + r * 0.3):
            return None
        if not self.clear_of_points(x, z, r) or not self.pl.free(x, z, r):
            return None
        return self.pl.add(name, x, z, theta, scale, **kw)

    def build(self):
        for f in self.zone.get("features", []):
            k = f["kind"]
            if k in ("town", "castle_town"):
                if self.city is None:
                    self.town(f)
            elif k == "castle":
                self.castle(f)
            elif k == "camp":
                self.camp(f)
            elif k == "outpost":
                self.outpost(f)
            elif k == "ruins":
                self.ruins(f)
            elif k == "arena":
                self.arena(f)
            elif k == "monument":
                self.try_add("cf_monument", f["center"][0], f["center"][1], 0.0)
        self.gates()
        self.bridges()
        DUNGEON.get(self.hf.stem, lambda s: None)(self)
        return self

    # Walls

    def wall_ring(self, c, radius, gate_dirs, style):
        wall, tower, gate = f"cf_wall_{style}", f"cf_tower_{style}", f"cf_gatehouse_{style}"
        c = np.asarray(c, float)
        gates = sorted(math.atan2(d[1], d[0]) % (2 * math.pi) for d in gate_dirs)
        half = GATE_HALF / radius
        arcs = []
        if not gates:
            arcs.append((0.0, 2 * math.pi, False))
        for i, a in enumerate(gates):
            b = gates[(i + 1) % len(gates)] + (2 * math.pi if i + 1 == len(gates) else 0.0)
            arcs.append((a + half, b - half, True))
        for a0, a1, _ in arcs:
            n = max(1, int(round(radius * (a1 - a0) / WALL_STEP)))
            ang = np.linspace(a0, a1, n + 1)
            pts = c + radius * np.stack([np.cos(ang), np.sin(ang)], axis=1)
            for i in range(n):
                p, q = pts[i], pts[i + 1]
                u = q - p
                mid = (p + q) / 2
                if (np.array([u[1], -u[0]]) @ (mid - c)) < 0:
                    u = -u
                self.pl.add(wall, mid[0], mid[1], yaw_along(u[0], u[1]), (np.linalg.norm(q - p) / 10 * 1.04, 1, 1),
                            footprint=6.0, fit=0.3)
            for i in range(3 if gates else 0, n - 1 if gates else n, 3):
                self.pl.add(tower, pts[i][0], pts[i][1], 0.0, footprint=4.0, fit=0.4)
        for d in gate_dirs:
            g = c + np.asarray(d) * radius
            self.pl.add(gate, g[0], g[1], yaw_facing(d[0], d[1]), footprint=9.0, fit=0.3)

    # Towns

    def town(self, f):
        c = np.asarray(f["center"], float)
        R = f["radiusM"]
        st = self.style
        dirs = [design.DIRECTIONS[g] for g in f.get("gates", [])]
        if f.get("walls"):
            self.wall_ring(c, R, dirs, st["wall"])
            ends = [c + np.asarray(d) * (R + 8) for d in dirs]
        else:
            ends = []
            for r in self.zone.get("roads", []):
                for key in ("from", "to"):
                    p = np.asarray(r[key], float)
                    if np.linalg.norm(p - c) < R + 20:
                        ends.append(p)
        for e in ends:
            self.streets.append((np.array([c, e]), STREET_HW, "cobble"))
        plaza = min(30.0, 0.3 * R)
        self.paved.append((c, plaza, "paving"))
        if R >= 80:
            ring = 0.55 * R
            a = np.linspace(0, 2 * np.pi, 49)
            self.streets.append((c + ring * np.stack([np.cos(a), np.sin(a)], axis=1), 3.0, "cobble"))
        if f["kind"] == "castle_town":
            self.keep(c, R, dirs, st["wall"])
        self.fountain(c, plaza)
        self.houses(c, R, plaza, ends)
        self.market(c, R)
        self.banners(c, R, dirs)
        self.clutter(c, R, plaza, ends)

    def fountain(self, c, plaza):
        for r in (0.0, 10.0, 14.0, 18.0):
            for a in np.linspace(0, 2 * np.pi, 8, endpoint=False) if r else [0.0]:
                x, z = c[0] + r * math.cos(a), c[1] + r * math.sin(a)
                if self.try_add("cf_fountain", x, z, 0.0):
                    return

    def clutter(self, c, R, plaza, ends):
        names = ["cf_tree_oak_c", "cf_tree_oak_c", "cf_bush_a", "cf_barrel", "cf_crate", "cf_well"]
        if self.style["houses"] == "karus":
            names = ["cf_tree_acacia_a", "cf_bush_dry_a", "cf_barrel", "cf_crate", "cf_well"]
        elif self.style["houses"] == "snow":
            names = ["cf_tree_snowpine_a", "cf_bush_snow_a", "cf_barrel", "cf_crate"]
        placed = 0
        for _ in range(int(R) * 2):
            if placed >= int(R / 4):
                return
            a = self.rng.uniform(0, 2 * np.pi)
            r = self.rng.uniform(plaza + 6, R - 8)
            x, z = c[0] + r * math.cos(a), c[1] + r * math.sin(a)
            if any(_seg_dist((x, z), c, e) < STREET_HW + 3 for e in ends):
                continue
            if self.try_add(names[self.rng.integers(len(names))], x, z, self.rng.uniform(0, 6.28)):
                placed += 1

    def keep(self, c, R, dirs, style):
        back = -np.sum(np.asarray(dirs, float), axis=0) if dirs else np.array([0.0, -1.0])
        back = back / max(np.linalg.norm(back), 1e-6)
        base = math.atan2(back[1], back[0])
        name = f"cf_keep_{style}"
        kr = MODELS[name].radius + 4
        for r in np.linspace(0.72 * R, 0.4 * R, 8):
            for da in (0.0, 0.3, -0.3, 0.6, -0.6):
                a = base + da
                x, z = c[0] + r * math.cos(a), c[1] + r * math.sin(a)
                if r + kr > R - 4:
                    continue
                if self.try_add(name, x, z, yaw_facing(c[0] - x, c[1] - z), clear=kr):
                    return

    def houses(self, c, R, plaza, ends):
        kinds = [f"cf_house_{self.style['houses']}_{k}" for k in ("a", "b", "c")]
        rings = [0.42, 0.72] if R < 110 else [0.38, 0.6, 0.82]
        for fr in rings:
            rr = fr * R
            a = self.rng.uniform(0, 2 * np.pi)
            end = a + 2 * np.pi
            while a < end:
                name = kinds[self.rng.choice(3, p=[0.45, 0.3, 0.25])]
                hr = MODELS[name].radius
                jr = rr + self.rng.uniform(-3.0, 3.0)
                x, z = c[0] + jr * math.cos(a), c[1] + jr * math.sin(a)
                a_step = (2 * hr + 3.0) / rr
                ok = rr - hr > plaza + 4 and rr + hr < R - 5
                for e in ends:
                    if _seg_dist((x, z), c, e) < hr + STREET_HW + 1.5:
                        ok = False
                yaw = yaw_facing(c[0] - x, c[1] - z) + self.rng.uniform(-0.12, 0.12)
                if ok and self.try_add(name, x, z, yaw, clear=hr + 2.0):
                    a += a_step
                else:
                    a += a_step * 0.35

    def market(self, c, R):
        for name, p in self.zone.get("npcSpots", {}).items():
            p = np.asarray(p, float)
            if np.linalg.norm(p - c) > R:
                continue
            d = p - c
            ln = np.linalg.norm(d)
            u = d / ln if ln > 1 else np.array([0.0, 1.0])
            if "merchant" in name:
                q = p + u * 3.2
                self.pl.add(f"cf_stall_{'abc'[len(self.pl.items) % 3]}", q[0], q[1], yaw_facing(-u[0], -u[1]),
                            footprint=2.2)
            elif "blacksmith" in name or "warehouse" in name:
                for k, off in enumerate(((3.0, 1.5), (3.4, -1.2), (4.2, 0.2))):
                    t = np.array([-u[1], u[0]])
                    q = p + u * off[0] + t * off[1]
                    model = "cf_barrel" if k % 2 else "cf_crate"
                    self.pl.add(model, q[0], q[1], self.rng.uniform(0, 6.28), footprint=0.8)

    def banners(self, c, R, dirs):
        nation = self.style["nation"]
        for d in dirs:
            d = np.asarray(d, float)
            t = np.array([-d[1], d[0]])
            for s in (-1, 1):
                q = c + d * (R - 9) + t * s * 6.0
                self.try_add(f"cf_banner_{nation}", q[0], q[1], yaw_facing(d[0], d[1]), clear=0.5)

    def castle(self, f):
        c = np.asarray(f["center"], float)
        R = f["radiusM"]
        dirs = [design.DIRECTIONS[g] for g in f.get("gates", [])]
        self.wall_ring(c, R, dirs, "stone")
        self.try_add("cf_keep_stone", c[0], c[1], yaw_facing(*dirs[0]) if dirs else 0.0)
        for d in dirs:
            self.streets.append((np.array([c, c + np.asarray(d) * (R + 8)]), STREET_HW, "cobble"))
        self.paved.append((c, 34.0, "paving"))
        for a in np.linspace(0, 2 * np.pi, 9, endpoint=False) + 0.2:
            x, z = c[0] + 0.7 * R * math.cos(a), c[1] + 0.7 * R * math.sin(a)
            if all(_seg_dist((x, z), c, c + np.asarray(d) * R) > 14 for d in dirs):
                self.try_add("cf_house_neutral_c", x, z, yaw_facing(c[0] - x, c[1] - z))
        self.banners(c, R, dirs)

    # Camps

    def road_dirs(self, c, R):
        out = []
        for r in self.zone.get("roads", []):
            for key, other in (("from", "to"), ("to", "from")):
                p = np.asarray(r[key], float)
                if np.linalg.norm(p - c) < R + 25:
                    d = np.asarray(r[other], float) - c
                    out.append(d / np.linalg.norm(d))
        return out

    def camp(self, f):
        c = np.asarray(f["center"], float)
        R = f["radiusM"]
        nation = ("karus" if design.feature_nation(f["name"]) == design.KARUS else
                  "elmorad" if design.feature_nation(f["name"]) == design.ELMORAD else "neutral")
        dirs = self.road_dirs(c, R) or [(np.array([self.hf.g.size / 2] * 2) - c) / np.linalg.norm(
            np.array([self.hf.g.size / 2] * 2) - c)]
        self.palisade_ring(c, R, dirs)
        ground = self.style.get("camp", "dirt")
        self.paved.append((c, R * 0.95, ground))
        for d in dirs:
            self.streets.append((np.array([c, c + d * (R + 6)]), 3.0, ground))
        n = int(2 * np.pi * 0.62 * R / 10)
        for i in range(n):
            a = 2 * np.pi * i / n + 0.15
            u = np.array([math.cos(a), math.sin(a)])
            if any(u @ d > 0.9 for d in dirs):
                continue
            x, z = c + u * 0.62 * R
            kind = "tent" if i % 3 else "yurt"
            self.try_add(f"cf_{kind}_{nation}", x, z, yaw_facing(-u[0], -u[1]))
        self.campfire(c, 7.0)
        self.scatter_pieces(c, 0.45 * R, ["cf_crate", "cf_barrel", "cf_crate"], 6, (0.9, 1.1))
        for d in dirs:
            t = np.array([-d[1], d[0]])
            for s in (-1, 1):
                q = c + d * (R - 6) + t * s * 7.0
                self.try_add(f"cf_banner_{nation}", q[0], q[1], yaw_facing(d[0], d[1]), clear=0.5)

    def palisade_ring(self, c, R, dirs, gap=7.0):
        n = max(8, int(round(2 * np.pi * R / 8.0)))
        for i in range(n):
            a0, a1 = 2 * np.pi * i / n, 2 * np.pi * (i + 1) / n
            p = c + R * np.array([math.cos(a0), math.sin(a0)])
            q = c + R * np.array([math.cos(a1), math.sin(a1)])
            mid = (p + q) / 2
            if any(np.linalg.norm(mid - (c + d * R)) < gap for d in dirs):
                continue
            seg = q - p
            self.pl.add("cf_palisade", mid[0], mid[1], yaw_along(seg[0], seg[1]),
                        (np.linalg.norm(seg) / 8.0 * 1.05, 1, 1), footprint=3.0, fit=0.3)
        for d in dirs:
            t = np.array([-d[1], d[0]])
            for s in (-1, 1):
                q = c + d * (R - 6.0) + t * s * (gap + 2.5)
                self.try_add("cf_watchtower", q[0], q[1], yaw_facing(d[0], d[1]), clear=3.0)

    def campfire(self, c, spread):
        for r in (0.0, spread, spread * 1.5, spread * 2):
            for a in np.linspace(0, 2 * np.pi, 8, endpoint=False) if r else [0.0]:
                x, z = c[0] + r * math.cos(a), c[1] + r * math.sin(a)
                if self.try_add("cf_campfire", x, z, 0.0):
                    return

    def outpost(self, f):
        c = np.asarray(f["center"], float)
        R = f["radiusM"]
        self.paved.append((c, R * 0.8, "dirt"))
        dirs = self.road_dirs(c, R)
        for i in range(6):
            a = 2 * np.pi * i / 6 + 0.4
            u = np.array([math.cos(a), math.sin(a)])
            if any(u @ d > 0.85 for d in dirs):
                continue
            q = c + u * 0.55 * R
            self.try_add("cf_tent_neutral" if i % 2 else "cf_yurt_neutral", q[0], q[1], yaw_facing(-u[0], -u[1]))
        q = c + np.array([0.7, -0.7]) * 0.6 * R
        self.try_add("cf_watchtower", q[0], q[1], 0.3)
        self.campfire(c, 6.0)
        for k in range(4):
            q = c + self.rng.uniform(-0.4, 0.4, 2) * R
            self.try_add("cf_crate" if k % 2 else "cf_barrel", q[0], q[1], self.rng.uniform(0, 6.28))

    # Ruins

    def ruins(self, f):
        style = RUIN_STYLE.get(f["name"], "fort")
        getattr(self, f"ruin_{style}")(np.asarray(f["center"], float), f["radiusM"])

    def outline(self, c, w, d, theta, piece="cf_ruin_wall_a", keep=0.7, length=10.0):
        ex = np.array([math.cos(theta), math.sin(theta)])
        ez = np.array([-ex[1], ex[0]])
        for side, (a, b) in enumerate(((-ez * d / 2 - ex * w / 2, -ez * d / 2 + ex * w / 2),
                                       (ez * d / 2 - ex * w / 2, ez * d / 2 + ex * w / 2),
                                       (-ex * w / 2 - ez * d / 2, -ex * w / 2 + ez * d / 2),
                                       (ex * w / 2 - ez * d / 2, ex * w / 2 + ez * d / 2))):
            n = max(1, int(round(np.linalg.norm(b - a) / length)))
            for i in range(n):
                if self.rng.random() > keep:
                    continue
                p = c + a + (b - a) * (i + 0.5) / n
                u = b - a
                self.try_add(piece, p[0], p[1], yaw_along(u[0], u[1]), clear=length * 0.45)

    def scatter_pieces(self, c, r, names, count, scale=(0.8, 1.3)):
        for _ in range(count * 3):
            if count <= 0:
                return
            a, d = self.rng.uniform(0, 2 * np.pi), r * math.sqrt(self.rng.random())
            x, z = c[0] + d * math.cos(a), c[1] + d * math.sin(a)
            name = names[self.rng.integers(len(names))]
            if self.try_add(name, x, z, self.rng.uniform(0, 6.28), self.rng.uniform(*scale)):
                count -= 1

    def colonnade(self, c, theta, rows, count, spacing, row_gap):
        ex = np.array([math.cos(theta), math.sin(theta)])
        ez = np.array([-ex[1], ex[0]])
        for r in range(rows):
            for i in range(count):
                p = c + ex * (i - (count - 1) / 2) * spacing + ez * (r - (rows - 1) / 2) * row_gap
                roll = self.rng.random()
                name = "cf_column" if roll < 0.6 else "cf_column_broken" if roll < 0.9 else "cf_column_fallen"
                self.try_add(name, p[0], p[1], self.rng.uniform(0, 6.28) if roll >= 0.9 else theta)

    def ring_of(self, c, r, name, count, keep=1.0, scale=1.0):
        for i in range(count):
            if self.rng.random() > keep:
                continue
            a = 2 * np.pi * i / count
            x, z = c[0] + r * math.cos(a), c[1] + r * math.sin(a)
            self.try_add(name, x, z, yaw_facing(c[0] - x, c[1] - z), scale)

    def ruin_chapel(self, c, r):
        th = self.rng.uniform(0, np.pi)
        self.outline(c, 26, 14, th, keep=0.65)
        ex = np.array([math.cos(th), math.sin(th)])
        q = c + ex * 15
        self.try_add("cf_ruin_arch", q[0], q[1], yaw_along(-ex[1], ex[0]))
        self.colonnade(c, th, 2, 3, 7.0, 7.0)
        self.graves(c - ex * 24, th, 3, 5)
        self.scatter_pieces(c, r, ["cf_tree_dead_a", "cf_column_fallen", "cf_rock_b"], 5)

    def graves(self, c, th, rows, cols):
        ex = np.array([math.cos(th), math.sin(th)])
        ez = np.array([-ex[1], ex[0]])
        for i in range(rows):
            for j in range(cols):
                p = c + ez * (j - (cols - 1) / 2) * 3.0 + ex * i * 3.5 + self.rng.uniform(-0.4, 0.4, 2)
                self.try_add("cf_gravestone", p[0], p[1], yaw_along(ez[0], ez[1]) + self.rng.uniform(-0.2, 0.2))

    def ruin_watch(self, c, r):
        self.ring_of(c, 9, "cf_ruin_wall_b", 6, keep=0.7)
        for k in range(3):
            a = k * 2.1
            q = c + 5 * np.array([math.cos(a), math.sin(a)])
            self.try_add("cf_column_broken", q[0], q[1], a, (1.6, 1.4, 1.6))
        q = c + np.array([22.0, -8.0])
        for i in range(3):
            a = i * 2.1
            p = q + 8 * np.array([math.cos(a), math.sin(a)])
            self.try_add("cf_tent_neutral", p[0], p[1], yaw_facing(q[0] - p[0], q[1] - p[1]))
        self.campfire(q, 3.0)
        self.scatter_pieces(c, r, ["cf_boulder_a", "cf_rock_a", "cf_ruin_wall_b"], 6)

    def ruin_temple(self, c, r):
        th = self.rng.uniform(0, np.pi)
        self.colonnade(c, th, 2, 7, 6.5, 14.0)
        ex = np.array([math.cos(th), math.sin(th)])
        q = c + ex * 28
        self.try_add("cf_monolith", q[0], q[1], th, 1.6)
        self.outline(c, 50, 24, th, keep=0.45)
        self.scatter_pieces(c, r, ["cf_boulder_red_a", "cf_column_fallen", "cf_rock_red_a", "cf_bush_dry_a"], 10)

    def ruin_graves(self, c, r):
        th = self.rng.uniform(0, np.pi)
        self.graves(c - np.array([math.cos(th), math.sin(th)]) * 12, th, 5, 8)
        self.graves(c + np.array([math.cos(th), math.sin(th)]) * 18, th + 0.3, 3, 6)
        self.scatter_pieces(c, r, ["cf_tree_dead_a", "cf_tree_dead_b", "cf_ruin_wall_b", "cf_column_fallen"], 12)

    def ruin_shrine(self, c, r):
        self.ring_of(c, 16, "cf_column", 10, keep=0.8)
        self.try_add("cf_monolith", c[0] + 2, c[1] + 2, 0.4, 1.8)
        self.scatter_pieces(c, r, ["cf_column_broken", "cf_bush_a", "cf_rock_b"], 8)

    def ruin_fort(self, c, r):
        th = self.rng.uniform(0, np.pi / 2)
        self.outline(c, 44, 44, th, keep=0.6)
        for s in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
            ex = np.array([math.cos(th), math.sin(th)])
            ez = np.array([-ex[1], ex[0]])
            q = c + ex * 22 * s[0] + ez * 22 * s[1]
            self.try_add("cf_column_broken", q[0], q[1], th, (3.0, 2.5, 3.0))
        self.scatter_pieces(c, r, ["cf_column_fallen", "cf_ruin_arch", "cf_rock_b", "cf_boulder_b"], 8)

    def ruin_citadel(self, c, r):
        th = 0.0
        self.outline(c, 60, 60, th, keep=0.6)
        for d in design.DIRECTIONS.values():
            q = c + np.asarray(d) * 30
            self.try_add("cf_ruin_arch", q[0], q[1], yaw_facing(d[0], d[1]))
        self.scatter_pieces(c, r, ["cf_ice_spike_a", "cf_column_broken", "cf_boulder_snow_a"], 14)

    def ruin_ice(self, c, r):
        self.scatter_pieces(c, r, ["cf_ice_spike_a", "cf_boulder_snow_a", "cf_rock_snow_a"], 18, (0.8, 1.6))

    def ruin_fortress(self, c, r):
        self.outline(c, 1.3 * r, 1.3 * r, 0.1, keep=0.55)
        self.outline(c, 0.6 * r, 0.6 * r, 0.1, piece="cf_ruin_wall_b", keep=0.6, length=8.0)
        self.scatter_pieces(c, r, ["cf_column_broken", "cf_ruin_arch", "cf_column_fallen", "cf_boulder_a"], 22)

    def ruin_circle(self, c, r):
        self.ring_of(c, 20, "cf_monolith", 12, scale=1.4)
        self.scatter_pieces(c, r, ["cf_rock_b", "cf_bush_a", "cf_column_fallen"], 6)

    def ruin_bandit_fort(self, c, r):
        R = 0.7 * r
        dirs = [np.array([1.0, 0.0]), np.array([-1.0, 0.0])]
        self.palisade_ring(c, R, dirs)
        for i in range(8):
            a = 2 * np.pi * i / 8 + 0.3
            u = np.array([math.cos(a), math.sin(a)])
            if abs(u[0]) > 0.85:
                continue
            q = c + u * 0.55 * R
            self.try_add("cf_tent_neutral", q[0], q[1], yaw_facing(-u[0], -u[1]))
        self.campfire(c, 6.0)
        self.scatter_pieces(c, R * 0.5, ["cf_crate", "cf_barrel"], 6)
        self.scatter_pieces(c, r, ["cf_ruin_wall_a", "cf_boulder_a", "cf_tree_dead_a"], 8)

    # Arena and gates

    def arena(self, f):
        c = np.asarray(f["center"], float)
        R = f["radiusM"]
        dirs = list(design.DIRECTIONS.values())
        n = int(round(2 * np.pi * (R + 1) / 8.0))
        for i in range(n):
            a0, a1 = 2 * np.pi * i / n, 2 * np.pi * (i + 1) / n
            p = c + (R + 1) * np.array([math.cos(a0), math.sin(a0)])
            q = c + (R + 1) * np.array([math.cos(a1), math.sin(a1)])
            mid = (p + q) / 2
            if any(np.linalg.norm(mid - (c + np.asarray(d) * (R + 1))) < 7.0 for d in dirs):
                continue
            s = q - p
            self.pl.add("cf_arena_wall", mid[0], mid[1], yaw_along(s[0], s[1]), (np.linalg.norm(s) / 8 * 1.03, 1, 1),
                        footprint=2.0)
        rs = R + 32
        n = int(round(2 * np.pi * rs / 10.5))
        for i in range(n):
            a = 2 * np.pi * (i + 0.5) / n
            u = np.array([math.cos(a), math.sin(a)])
            q = c + u * rs
            self.pl.add("cf_arena_stand", q[0], q[1], yaw_facing(-u[0], -u[1]), (1.08, 1, 1), footprint=5.0)
        self.paved.append((c, R, "sand"))
        for d in dirs:
            d = np.asarray(d)
            t = np.array([-d[1], d[0]])
            for s in (-1, 1):
                q = c + d * (R + 3) + t * s * 6.0
                self.try_add("cf_banner_karus" if s < 0 else "cf_banner_elmorad", q[0], q[1],
                             yaw_facing(-d[0], -d[1]), clear=0.5)

    def gates(self):
        for w in design.warp_gates(self.zone):
            at = w["gate"]["at"]
            self.pl.add("cf_warp_stone", at[0], at[1], 0.0, event=(w["event"], 5, w["belong"], 0),
                        footprint=4.5, collide=False)
        mid = self.hf.g.size / 2
        for g in design.portals(self.zone):
            at = g["at"]
            self.pl.add("cf_portal", at[0], at[1], yaw_facing(mid - at[0], mid - at[1]), footprint=5.0)

    def bridges(self):
        for b in self.hf.bridges:
            a, e = b["a"], b["b"]
            u = e - a
            ln = float(np.linalg.norm(u))
            mid = (a + e) / 2
            self.pl.add(self.hf.bridge_model, mid[0], mid[1], yaw_along(u[0], u[1]), (ln / 10.0, 1.0, 1.0),
                        y=b["deck"], footprint=ln / 2)
            self.streets.append((np.array([a, e]), 3.5, "cobble"))


def _seg_dist(p, a, b):
    p, a, b = (np.asarray(v, float) for v in (p, a, b))
    d = b - a
    t = np.clip((p - a) @ d / max(d @ d, 1e-9), 0, 1)
    return float(np.linalg.norm(p - (a + t * d)))


def dungeon_081(lay):
    for z in np.arange(44, 206, 14):
        if abs(z - 120) < 30:
            continue
        lay.try_add("cf_mine_support", 128, z, yaw_along(1.0, 0.0), clear=1.0)
    lay.scatter_pieces((128, 30), 10, ["cf_crate", "cf_barrel"], 5)
    lay.ring_of((128, 225), 22, "cf_stalagmite_a", 10, keep=0.8)


def dungeon_032(lay):
    for z in np.arange(80, 440, 40):
        for s in (-1, 1):
            lay.try_add("cf_monolith", 256 + s * 11, z, yaw_facing(-s, 0), 1.5)
    lay.ring_of((256, 260), 50, "cf_lava_rock_a", 14, keep=0.8, scale=1.4)
    lay.ring_of((256, 460), 32, "cf_lava_rock_a", 10, keep=0.9, scale=1.2)
    lay.scatter_pieces((256, 40), 22, ["cf_crate", "cf_barrel"], 4)


def dungeon_082(lay):
    for z in np.arange(40, 205, 14):
        if abs(z - 120) < 44:
            continue
        for s in (-1, 1):
            roll = lay.rng.random()
            name = "cf_column" if roll < 0.7 else "cf_column_broken"
            lay.try_add(name, 128 + s * 9, z, 0.0)
    for z in (50, 192):
        lay.try_add("cf_ruin_arch", 128, z, yaw_facing(0.0, 1.0), clear=1.0)
    lay.ring_of((128, 120), 40, "cf_column", 14, keep=0.75)
    lay.ring_of((128, 225), 22, "cf_monolith", 8, keep=0.9, scale=1.3)
    for c, r, n in (((128, 120), 52, 18), ((128, 225), 34, 12)):
        for i in range(n):
            a = 2 * np.pi * i / n
            u = np.array([math.cos(a), math.sin(a)])
            if abs(u[0]) < 0.35:
                continue
            q = np.asarray(c) + u * r
            lay.try_add("cf_ruin_wall_a", q[0], q[1], yaw_along(-u[1], u[0]), clear=4.0)


def farms_030(lay):
    hf = lay.hf
    road_d = np.full_like(hf.H, 1e6)
    for pts in hf.roads:
        road_d = np.minimum(road_d, polyline_dist(hf.X, hf.Z, pts))
    for _ in range(400):
        if len(lay.fields) >= 22:
            break
        c = np.array([lay.rng.uniform(120, 900), lay.rng.uniform(70, 430)])
        hx, hz = lay.rng.uniform(16, 26), lay.rng.uniform(10, 16)
        th = lay.rng.uniform(-0.25, 0.25)
        u = np.array([math.cos(th), math.sin(th)])
        r = math.hypot(hx, hz)
        if np.linalg.norm(c - np.array([512.0, 200.0])) < 100 + r:
            continue
        if float(hf.g.sample(road_d, c[0], c[1])) < r + 8 or not lay.clear_of_points(c[0], c[1], 6.0):
            continue
        if float(hf.g.sample(hf.slope, c[0], c[1])) > 8 or not lay.pl.free(c[0], c[1], r):
            continue
        if any(np.linalg.norm(c - f[0]) < r + math.hypot(f[2], f[3]) + 6 for f in lay.fields):
            continue
        lay.fields.append((c, u, hx, hz))
        lay.pl.discs.append((c[0], c[1], r * 0.8))
        t = np.array([-u[1], u[0]])
        corners = [c - u * hx - t * hz, c + u * hx - t * hz, c + u * hx + t * hz, c - u * hx + t * hz]
        gap = lay.rng.integers(4)
        for side in range(4):
            if side == gap:
                continue
            a, b = corners[side], corners[(side + 1) % 4]
            n = max(1, int(round(np.linalg.norm(b - a) / 4.2)))
            for i in range(n):
                p = a + (b - a) * (i + 0.5) / n
                d = b - a
                lay.pl.add("cf_fence", p[0], p[1], yaw_along(d[0], d[1]), (np.linalg.norm(d) / n / 4.2, 1, 1),
                           footprint=0.5)
    for k in range(3):
        q = np.array([512.0, 200.0]) + np.array([math.cos(k * 2.3), math.sin(k * 2.3)]) * 34
        lay.try_add("cf_well" if k == 0 else "cf_crate", q[0], q[1], 0.0)


def steppe_071(lay):
    for name in ("west_ruins", "east_ruins"):
        s = next(a for a in lay.zone["spawnAreas"] if a["name"] == name)
        c = np.asarray(s["center"], float)
        lay.ruin_fort(c, 60.0)
        for k in range(5):
            a = k * 1.3 + lay.rng.uniform(0, 0.5)
            q = c + np.array([math.cos(a), math.sin(a)]) * lay.rng.uniform(70, 150)
            lay.outline(q, lay.rng.uniform(14, 26), lay.rng.uniform(10, 18), lay.rng.uniform(0, np.pi), keep=0.5)
            lay.scatter_pieces(q, 20, ["cf_column_broken", "cf_column_fallen", "cf_boulder_a"], 3)
    for _ in range(14):
        q = lay.rng.uniform(250, 1800, 2)
        lay.scatter_pieces(q, 18, ["cf_ruin_wall_b", "cf_column_fallen", "cf_column_broken", "cf_boulder_a"], 3)


DUNGEON = {"zone_071": steppe_071, "zone_081": dungeon_081, "zone_032": dungeon_032, "zone_082": dungeon_082,
           "zone_030": farms_030}
