"""Armour icons: slot shape x class material x tier ornament."""
import numpy as np

from paint import Part, curve, ellipse_mask, glow, grid, line_mask, poly_mask, rgb, ribbon, value_noise
from style import R, RUNE, background, halo, shadow, sparkles, tier

LEATHER = {1: "#7a5232", 2: "#5a3a24", 3: "#2f4a4e", 4: "#2a2226", 5: "#5a1a1e", 6: "#efe6d4"}
CLOTH = {1: "#7c7064", 2: "#2f4f9a", 3: "#18747a", 4: "#5b2a8c", 5: "#9a1c2a", 6: "#f4f1ea"}
LINEN = {1: "#c9bca0", 2: "#dcd6c8", 3: "#e8eef2", 4: "#f2eee6", 5: "#e8e0d6", 6: "#ffffff"}
TABARD_MARK = {1: "#8a6d52", 2: "#3f6fb0", 3: "#1c8a8e", 4: "#c89a2c", 5: "#b01e28", 6: "#e8b84a"}


def sym(half):
    right = [(x, y) for x, y in half]
    left = [(1 - x, y) for x, y in reversed(half)]
    return right + left


def chain_tex(scale=0.03, seed=0):
    x, y = grid(R)
    row = np.floor(y / scale)
    xs = x + (row % 2) * scale * 0.5
    fx = (xs % scale) / scale - 0.5
    fy = (y % scale) / scale - 0.5
    d = np.sqrt(fx ** 2 + fy ** 2)
    ring = np.clip(1 - np.abs(d - 0.32) / 0.14, 0, 1)
    return 0.55 + 0.6 * ring


def weave_tex(seed):
    x, y = grid(R)
    w = 0.5 + 0.5 * np.sin(x * R * 1.3) * np.sin(y * R * 1.3)
    return 0.86 + 0.1 * w + 0.12 * value_noise(R, 12, seed, 2)


def leather_tex(seed):
    return 0.78 + 0.34 * value_noise(R, 14, seed, 3)


def pm(pts):
    return poly_mask(R, pts)


def star_mark(cx, cy, r, thin=0.28):
    pts = []
    for i in range(8):
        a = i * np.pi / 4 - np.pi / 2
        rr = r if i % 2 == 0 else r * thin
        pts.append((cx + np.cos(a) * rr, cy + np.sin(a) * rr * 1.25))
    return pm(pts)


class Look:
    def __init__(self, cls, t, seed):
        p = tier(t)
        self.t = t
        self.p = p
        self.cls = cls
        self.seed = seed
        self.metal = rgb(p["metal"]) * (0.62 if t == 5 else 1.0)
        self.trim = p["trim"]
        self.gem = p["gem"]

    def main(self, mask, bevel=14, strength=None, profile="round"):
        c = self.cls
        if c == "Warrior":
            return Part(mask, "metal", self.metal, bevel=bevel, strength=strength or 2.6, gloss=45, profile=profile)
        if c == "Rogue":
            return Part(mask, "matte", LEATHER[self.t], bevel=bevel, strength=strength or 2.2, tex=leather_tex(self.seed),
                        spec=0.3 if self.t >= 4 else 0.18, gloss=16, profile=profile)
        if c == "Mage":
            return Part(mask, "matte", CLOTH[self.t], bevel=bevel, strength=strength or 1.8, tex=weave_tex(self.seed),
                        spec=0.14, gloss=10, profile=profile)
        return Part(mask, "metal", self.metal * 0.9, bevel=bevel, strength=strength or 1.6, tex=chain_tex(),
                    gloss=30, profile=profile)

    def cloth(self, mask, bevel=12):
        if self.cls == "Priest":
            return Part(mask, "matte", LINEN[self.t], bevel=bevel, strength=1.6, tex=weave_tex(self.seed + 1), spec=0.12)
        return Part(mask, "matte", CLOTH[self.t], bevel=bevel, strength=1.6, tex=weave_tex(self.seed + 1), spec=0.12)

    def trim_part(self, mask, bevel=5, outline=3.0):
        return Part(mask, "metal", self.trim, bevel=bevel, strength=3.0, gloss=35, outline=outline)

    def gem_part(self, cx, cy, r):
        return Part(ellipse_mask(R, cx, cy, r, r), "gem", self.gem, bevel=r * R * 0.8, outline=2.5)

    def rune_glow(self, cv, mask):
        if self.t >= 5:
            glow(cv, mask, rgb(RUNE[self.t]), 4, 1.1)
            cv.over(rgb(RUNE[self.t]), mask)


def start(t, mask):
    cv = background(t)
    halo(cv, t)
    shadow(cv, mask)
    if t >= 5:
        glow(cv, mask, rgb(tier(t)["glow"]), 10, 0.45)
    return cv


def studs(cv, look, points, r=0.014):
    m = np.zeros((R, R), np.float32)
    for x, y in points:
        m = np.maximum(m, ellipse_mask(R, x, y, r, r))
    Part(m, "metal", look.trim if look.t >= 3 else "#b8bcc4", bevel=3, outline=1.5).paint(cv)


def helmet(cls, t, seed):
    L = Look(cls, t, seed)
    if cls == "Warrior":
        dome = sym(list(curve((0.5, 0.14), (0.76, 0.14), (0.78, 0.42), 12)) + [(0.78, 0.74), (0.7, 0.86), (0.5, 0.9)])
        mask = pm(dome)
        cv = start(t, mask)
        if t >= 4:
            crest = sym([(0.5, 0.02), (0.56, 0.08), (0.54, 0.2)]) if t == 4 else None
            if t == 5:
                horns = [pm([(0.72, 0.36), (0.9, 0.2), (0.96, 0.02), (0.84, 0.18), (0.7, 0.26)]),
                         pm([(0.28, 0.36), (0.1, 0.2), (0.04, 0.02), (0.16, 0.18), (0.3, 0.26)])]
                for h in horns:
                    Part(h, "matte", "#e8dcc0", bevel=8, strength=3, spec=0.4, gloss=20).paint(cv)
            elif t == 6:
                for s in (1, -1):
                    wing = pm([(0.5 + s * 0.26, 0.4), (0.5 + s * 0.46, 0.12), (0.5 + s * 0.44, 0.3), (0.5 + s * 0.48, 0.28),
                               (0.5 + s * 0.42, 0.44), (0.5 + s * 0.46, 0.44), (0.5 + s * 0.3, 0.56)])
                    Part(wing, "metal", L.trim, bevel=6, strength=3).paint(cv)
            if crest:
                Part(pm(crest), "metal", L.trim, bevel=5).paint(cv)
        L.main(mask, bevel=30, strength=2.2).paint(cv)
        ridge = pm([(0.48, 0.14), (0.52, 0.14), (0.53, 0.88), (0.47, 0.88)])
        L.trim_part(ridge, outline=2).paint(cv)
        slit = pm([(0.26, 0.47), (0.74, 0.47), (0.72, 0.53), (0.28, 0.53)])
        cv.over(rgb("#050404"), slit)
        if t >= 5:
            eyes = np.maximum(ellipse_mask(R, 0.38, 0.5, 0.05, 0.018), ellipse_mask(R, 0.62, 0.5, 0.05, 0.018))
            L.rune_glow(cv, eyes)
        holes = np.zeros((R, R), np.float32)
        for i in range(3):
            for s in (1, -1):
                holes = np.maximum(holes, ellipse_mask(R, 0.5 + s * (0.1 + i * 0.07), 0.66 + i * 0.02, 0.013, 0.013))
        cv.over(rgb("#080606"), holes)
        if t >= 2:
            band = pm(sym([(0.5, 0.3), (0.78, 0.33), (0.785, 0.38), (0.5, 0.36)]))
            L.trim_part(band, outline=2).paint(cv)
        if t >= 3:
            L.gem_part(0.5, 0.33, 0.028).paint(cv)
    elif cls == "Rogue":
        hood = sym(list(curve((0.5, 0.08), (0.8, 0.1), (0.82, 0.5), 12)) + [(0.86, 0.88), (0.5, 0.94)])
        mask = pm(hood)
        cv = start(t, mask)
        L.main(mask, bevel=26, strength=2.0).paint(cv)
        face = pm(sym(list(curve((0.5, 0.3), (0.68, 0.3), (0.68, 0.56), 8)) + [(0.62, 0.74), (0.5, 0.78)]))
        cv.over(rgb("#0a0706"), face)
        shade = pm(sym([(0.5, 0.3), (0.68, 0.34), (0.66, 0.42), (0.5, 0.4)]))
        cv.over(rgb("#000000"), shade * 0.5)
        if t >= 2:
            mask2 = pm(sym([(0.5, 0.56), (0.66, 0.52), (0.64, 0.74), (0.5, 0.8)]))
            Part(mask2, "matte", "#1e1a1c" if t < 6 else "#d8d0c0", bevel=6, spec=0.2, outline=2).paint(cv)
        eyes = np.maximum(ellipse_mask(R, 0.43, 0.47, 0.03, 0.013), ellipse_mask(R, 0.57, 0.47, 0.03, 0.013))
        if t >= 3:
            glow(cv, eyes, rgb(L.gem if t < 5 else RUNE[t]), 3, 0.9)
            cv.add(rgb("#ffffff"), eyes * 0.5)
        seam = line_mask(R, [(0.5, 0.09), (0.5, 0.3)], 0.008)
        cv.over(rgb("#000000"), seam * 0.5)
        if t >= 3:
            clasp_y = 0.86
            L.trim_part(ellipse_mask(R, 0.5, clasp_y, 0.04, 0.03), outline=2).paint(cv)
        if t >= 4:
            studs(cv, L, [(0.5 + s * x, y) for s in (1, -1) for x, y in ((0.27, 0.34), (0.3, 0.5), (0.31, 0.66))])
    elif cls == "Mage":
        hat = pm([(0.5, 0.04), (0.56, 0.12), (0.7, 0.66), (0.3, 0.66), (0.44, 0.12)])
        tip = pm([(0.5, 0.04), (0.44, 0.12), (0.34, 0.2), (0.3, 0.16), (0.44, 0.07)])
        brim = ellipse_mask(R, 0.5, 0.7, 0.42, 0.11)
        mask = np.maximum(np.maximum(hat, brim), tip)
        cv = start(t, mask)
        L.main(brim, bevel=14, strength=2.0).paint(cv)
        L.main(np.maximum(hat, tip), bevel=20, strength=2.0).paint(cv)
        band = pm([(0.33, 0.56), (0.67, 0.56), (0.69, 0.64), (0.31, 0.64)])
        L.trim_part(band, outline=2).paint(cv) if t >= 2 else Part(band, "matte", "#3a2a1c", bevel=4, outline=2).paint(cv)
        if t >= 2:
            L.gem_part(0.5, 0.6, 0.03 + 0.003 * t).paint(cv)
        if t >= 3:
            for i, (x, y) in enumerate(((0.47, 0.3), (0.55, 0.42), (0.44, 0.47))):
                st = pm([(x, y - 0.03), (x + 0.012, y), (x, y + 0.03), (x - 0.012, y)])
                glow(cv, st, rgb("#fff4c0"), 3, 0.6)
                cv.add(rgb("#fff4c0"), st)
    else:
        coif = sym(list(curve((0.5, 0.12), (0.78, 0.12), (0.78, 0.46), 12)) + [(0.8, 0.84), (0.5, 0.9)])
        mask = pm(coif)
        mitre = pm(sym([(0.5, 0.02), (0.64, 0.14), (0.66, 0.34), (0.5, 0.36)]))
        cv = start(t, np.maximum(mask, mitre))
        L.main(mask, bevel=24, strength=1.6).paint(cv)
        face = pm(sym(list(curve((0.5, 0.3), (0.65, 0.3), (0.66, 0.5), 8)) + [(0.62, 0.7), (0.5, 0.74)]))
        cv.over(rgb("#0b0908"), face)
        L.cloth(mitre, bevel=12).paint(cv)
        cross = star_mark(0.5, 0.2, 0.075)
        Part(cross, "metal", TABARD_MARK[t] if t != 1 else "#a08a60", bevel=3, outline=2).paint(cv)
        band = pm(sym([(0.5, 0.33), (0.7, 0.3), (0.72, 0.36), (0.5, 0.39)]))
        L.trim_part(band, outline=2).paint(cv)
        if t >= 3:
            L.gem_part(0.5, 0.36, 0.026).paint(cv)
        if t >= 4:
            ring = np.clip(ellipse_mask(R, 0.5, 0.14, 0.3, 0.07) - ellipse_mask(R, 0.5, 0.14, 0.26, 0.05), 0, 1)
            glow(cv, ring, rgb("#ffe7a0"), 4, 0.9)
            cv.add(rgb("#fff0c0"), ring)
    sparkles(cv, t, seed)
    return cv


def chest(cls, t, seed):
    L = Look(cls, t, seed)
    torso = sym([(0.5, 0.22), (0.66, 0.2), (0.72, 0.3), (0.7, 0.62), (0.66, 0.9), (0.5, 0.93)])
    if cls == "Warrior":
        mask = pm(torso)
        lames = []
        for sd in (1, -1):
            side = []
            for i in (2, 1, 0):
                arc = curve((0.5 + sd * 0.13, 0.19 + 0.065 * i), (0.5 + sd * 0.33, 0.13 + 0.065 * i), (0.5 + sd * 0.37, 0.42 + 0.06 * i), 14)
                wid = [0.058 * (0.6 + 0.4 * np.sin(np.pi * k / 13)) for k in range(14)]
                side.append(pm(ribbon(arc, wid)))
            lames.append(side)
        allsh = np.zeros((R, R), np.float32)
        for side in lames:
            for m in side:
                allsh = np.maximum(allsh, m)
        cv = start(t, np.maximum(mask, allsh))
        gorget = pm(sym([(0.5, 0.14), (0.62, 0.15), (0.64, 0.26), (0.5, 0.28)]))
        L.main(gorget, bevel=8).paint(cv)
        L.main(mask, bevel=34, strength=2.4).paint(cv)
        ridge = pm([(0.49, 0.26), (0.51, 0.26), (0.515, 0.62), (0.485, 0.62)])
        cv.add(np.array([0.3, 0.3, 0.3], np.float32), ridge * 0.6)
        for i in range(3):
            y = 0.64 + i * 0.09
            plate = pm(sym([(0.5, y), (0.69 - i * 0.012, y - 0.01), (0.68 - i * 0.012, y + 0.075), (0.5, y + 0.085)]))
            L.main(plate, bevel=8).paint(cv)
        for side in lames:
            for i, m in enumerate(side):
                L.main(m, bevel=10, strength=2.6).paint(cv)
                if i == len(side) - 1 and t >= 2:
                    rim = np.clip(m - np.roll(m, 4, axis=0), 0, 1)
                    L.trim_part(rim, bevel=2, outline=0).paint(cv)
        if t >= 3:
            L.trim_part(pm(sym([(0.5, 0.26), (0.6, 0.27), (0.5, 0.36)])), outline=2).paint(cv)
        if t >= 4:
            L.gem_part(0.5, 0.42, 0.036).paint(cv)
        if t >= 5:
            runes = np.maximum(line_mask(R, [(0.38, 0.4), (0.44, 0.5), (0.38, 0.58)], 0.012),
                               line_mask(R, [(0.62, 0.4), (0.56, 0.5), (0.62, 0.58)], 0.012))
            L.rune_glow(cv, runes)
        studs(cv, L, [(0.5 + s * 0.3, 0.2) for s in (1, -1)], 0.012)
    elif cls == "Rogue":
        body = sym([(0.5, 0.2), (0.62, 0.16), (0.8, 0.22), (0.84, 0.42), (0.74, 0.44), (0.7, 0.9), (0.5, 0.93)])
        mask = pm(body)
        cv = start(t, mask)
        L.main(mask, bevel=26, strength=2.0).paint(cv)
        collar = pm(sym([(0.5, 0.26), (0.58, 0.14), (0.66, 0.16), (0.56, 0.36)]))
        L.main(collar, bevel=8).paint(cv)
        cv.over(rgb("#0a0706"), pm(sym([(0.5, 0.2), (0.56, 0.18), (0.5, 0.34)])))
        for a, b in (((0.3, 0.26), (0.7, 0.8)), ((0.7, 0.26), (0.3, 0.8))):
            strap = line_mask(R, [a, b], 0.05)
            Part(strap * mask, "matte", "#1c1410" if t < 6 else "#b8a88c", bevel=5, outline=2, spec=0.3,
                 tex=leather_tex(seed + 7)).paint(cv)
        L.trim_part(ellipse_mask(R, 0.5, 0.53, 0.05, 0.05), outline=2).paint(cv)
        belt = pm(sym([(0.5, 0.78), (0.71, 0.77), (0.71, 0.84), (0.5, 0.85)]))
        Part(belt, "matte", "#241a14", bevel=4, outline=2, spec=0.3).paint(cv)
        L.trim_part(pm([(0.45, 0.76), (0.55, 0.76), (0.55, 0.86), (0.45, 0.86)]), outline=2).paint(cv)
        if t >= 3:
            studs(cv, L, [(0.5 + s * x, y) for s in (1, -1) for x, y in ((0.28, 0.3), (0.25, 0.4), (0.18, 0.62), (0.18, 0.7))])
        if t >= 4:
            L.gem_part(0.5, 0.53, 0.028).paint(cv)
    elif cls == "Mage":
        robe = sym([(0.5, 0.2), (0.62, 0.16), (0.84, 0.28), (0.9, 0.56), (0.76, 0.58), (0.72, 0.94), (0.5, 0.95)])
        mask = pm(robe)
        cv = start(t, mask)
        L.main(mask, bevel=22, strength=1.8).paint(cv)
        lapel = pm([(0.5, 0.62), (0.4, 0.2), (0.46, 0.18), (0.5, 0.4), (0.54, 0.18), (0.6, 0.2)])
        Part(lapel, "matte", "#1a1414" if t < 6 else "#d8c89a", bevel=6, outline=2, spec=0.2).paint(cv)
        trimline = np.maximum(line_mask(R, [(0.4, 0.2), (0.5, 0.62), (0.6, 0.2)], 0.022),
                              line_mask(R, [(0.28, 0.9), (0.72, 0.9)], 0.02))
        if t >= 2:
            L.trim_part(trimline * mask, bevel=3, outline=1.5).paint(cv)
        cuffs = [pm([(0.5 + s * 0.76, 0.5), (0.5 + s * 0.9, 0.54), (0.5 + s * 0.88, 0.6), (0.5 + s * 0.74, 0.58)]) for s in (1,)]
        cuffs = [pm([(0.76, 0.5), (0.9, 0.52), (0.9, 0.58), (0.76, 0.58)]), pm([(0.24, 0.5), (0.1, 0.52), (0.1, 0.58), (0.24, 0.58)])]
        for c in cuffs:
            L.trim_part(c, outline=2).paint(cv) if t >= 3 else Part(c, "matte", "#3a2e24", bevel=4, outline=2).paint(cv)
        sash = pm(sym([(0.5, 0.64), (0.72, 0.62), (0.72, 0.7), (0.5, 0.72)]))
        Part(sash, "matte", L.gem if t >= 2 else "#4a3a2a", bevel=5, outline=2, spec=0.3).paint(cv)
        if t >= 3:
            L.gem_part(0.5, 0.67, 0.03).paint(cv)
        if t >= 5:
            sig = np.maximum(line_mask(R, [(0.3, 0.76), (0.36, 0.84)], 0.01), line_mask(R, [(0.7, 0.76), (0.64, 0.84)], 0.01))
            L.rune_glow(cv, sig)
    else:
        mask = pm(sym([(0.5, 0.2), (0.62, 0.17), (0.82, 0.24), (0.86, 0.5), (0.74, 0.52), (0.72, 0.92), (0.5, 0.94)]))
        cv = start(t, mask)
        L.main(mask, bevel=22, strength=1.6).paint(cv)
        tab = pm(sym([(0.5, 0.2), (0.62, 0.2), (0.62, 0.95), (0.5, 0.97)]))
        L.cloth(tab).paint(cv)
        edge = np.clip(tab - pm(sym([(0.5, 0.22), (0.595, 0.22), (0.595, 0.93), (0.5, 0.95)])), 0, 1)
        if t >= 2:
            L.trim_part(edge, bevel=2, outline=0).paint(cv)
        mark = star_mark(0.5, 0.445, 0.1)
        Part(mark, "metal" if t >= 4 else "matte", TABARD_MARK[t], bevel=4, outline=1.5, spec=0.3).paint(cv)
        shoulders = [ellipse_mask(R, 0.5 + s * 0.28, 0.27, 0.12, 0.09) for s in (1, -1)]
        for sh in shoulders:
            Part(sh, "metal", L.trim if t >= 3 else L.metal, bevel=14, strength=2.4).paint(cv)
        if t >= 4:
            L.gem_part(0.5, 0.445, 0.028).paint(cv)
        if t >= 5:
            h = np.clip(ellipse_mask(R, 0.5, 0.445, 0.09, 0.09) - ellipse_mask(R, 0.5, 0.445, 0.075, 0.075), 0, 1)
            L.rune_glow(cv, h)
    sparkles(cv, t, seed)
    return cv


def legs(cls, t, seed):
    L = Look(cls, t, seed)
    if cls == "Mage":
        skirt = sym([(0.5, 0.14), (0.68, 0.14), (0.72, 0.4), (0.84, 0.9), (0.5, 0.94)])
        mask = pm(skirt)
        cv = start(t, mask)
        L.main(mask, bevel=22, strength=1.7).paint(cv)
        for x in (0.42, 0.58):
            fold = line_mask(R, [(x, 0.24), (x + (x - 0.5) * 0.8, 0.88)], 0.02)
            cv.over(np.zeros(3, np.float32), fold * mask * 0.35)
        hem = np.clip(mask - pm(sym([(0.5, 0.0), (0.9, 0.0), (0.9, 0.84), (0.5, 0.87)])), 0, 1)
        belt = pm(sym([(0.5, 0.13), (0.69, 0.13), (0.7, 0.21), (0.5, 0.22)]))
        if t >= 2:
            L.trim_part(hem, bevel=3, outline=0).paint(cv)
        Part(belt, "matte", L.gem if t >= 2 else "#4a3a2a", bevel=4, outline=2, spec=0.3).paint(cv)
        if t >= 3:
            L.gem_part(0.5, 0.175, 0.03).paint(cv)
            panel = pm(sym([(0.5, 0.22), (0.56, 0.22), (0.58, 0.86), (0.5, 0.88)]))
            L.trim_part(np.clip(panel - pm(sym([(0.5, 0.24), (0.545, 0.24), (0.565, 0.84), (0.5, 0.86)])), 0, 1),
                        bevel=2, outline=0).paint(cv)
        if t >= 5:
            L.rune_glow(cv, np.maximum(line_mask(R, [(0.36, 0.6), (0.33, 0.72)], 0.01), line_mask(R, [(0.64, 0.6), (0.67, 0.72)], 0.01)))
        sparkles(cv, t, seed)
        return cv
    half = [(0.495, 0.18), (0.25, 0.18)] + list(curve((0.25, 0.18), (0.2, 0.46), (0.3, 0.64), 10))[1:] +         list(curve((0.3, 0.64), (0.34, 0.8), (0.33, 0.94), 8))[1:] + [(0.475, 0.94)] +         list(curve((0.475, 0.94), (0.46, 0.7), (0.495, 0.34), 10))[1:]
    legs_l = pm(half)
    legs_r = pm([(1 - x, y) for x, y in half])
    mask = np.maximum(legs_l, legs_r)
    cv = start(t, mask)
    for m in (legs_l, legs_r):
        L.main(m, bevel=20, strength=2.2).paint(cv)
    if cls == "Warrior":
        for s in (1, -1):
            knee = ellipse_mask(R, 0.5 + s * 0.12, 0.6, 0.085, 0.07)
            L.main(knee, bevel=14, strength=2.6).paint(cv)
            L.trim_part(ellipse_mask(R, 0.5 + s * 0.12, 0.6, 0.025, 0.025), outline=1.5).paint(cv)
        tassets = [pm([(0.5 + s * 0.02, 0.12), (0.5 + s * 0.27, 0.12), (0.5 + s * 0.28, 0.34), (0.5 + s * 0.03, 0.36)]) for s in (1, -1)]
        for m in tassets:
            L.main(m, bevel=10).paint(cv)
        belt = pm([(0.22, 0.1), (0.78, 0.1), (0.78, 0.16), (0.22, 0.16)])
        L.trim_part(belt, outline=2).paint(cv)
        if t >= 4:
            L.gem_part(0.5, 0.13, 0.03).paint(cv)
        if t >= 5:
            L.rune_glow(cv, np.maximum(line_mask(R, [(0.36, 0.72), (0.4, 0.86)], 0.012), line_mask(R, [(0.64, 0.72), (0.6, 0.86)], 0.012)))
    elif cls == "Rogue":
        for s in (1, -1):
            pad = ellipse_mask(R, 0.5 + s * 0.13, 0.6, 0.08, 0.065)
            Part(pad, "matte", "#1c1410" if t < 6 else "#c8b89c", bevel=6, outline=2, spec=0.3, tex=leather_tex(seed + 3)).paint(cv)
            for y in (0.34, 0.76):
                strap = pm([(0.5 + s * 0.02, y), (0.5 + s * 0.24, y - 0.01), (0.5 + s * 0.23, y + 0.03), (0.5 + s * 0.02, y + 0.04)])
                Part(strap * mask, "matte", "#241a14", bevel=3, outline=1.5).paint(cv)
                studs(cv, L, [(0.5 + s * 0.13, y + 0.015)], 0.012)
        belt = pm([(0.24, 0.12), (0.76, 0.12), (0.76, 0.2), (0.24, 0.2)])
        Part(belt, "matte", "#241a14", bevel=4, outline=2).paint(cv)
        L.trim_part(pm([(0.45, 0.11), (0.55, 0.11), (0.55, 0.21), (0.45, 0.21)]), outline=2).paint(cv)
        if t >= 4:
            L.gem_part(0.5, 0.16, 0.024).paint(cv)
    else:
        panel = pm(sym([(0.5, 0.14), (0.62, 0.14), (0.6, 0.78), (0.5, 0.84)]))
        L.cloth(panel).paint(cv)
        mark = star_mark(0.5, 0.37, 0.085)
        Part(mark, "matte", TABARD_MARK[t], bevel=3, outline=1.5, spec=0.3).paint(cv)
        belt = pm([(0.24, 0.1), (0.76, 0.1), (0.76, 0.16), (0.24, 0.16)])
        L.trim_part(belt, outline=2).paint(cv)
        for s in (1, -1):
            knee = ellipse_mask(R, 0.5 + s * 0.17, 0.62, 0.06, 0.05)
            Part(knee, "metal", L.trim if t >= 3 else L.metal, bevel=10, strength=2.6).paint(cv)
        if t >= 4:
            L.gem_part(0.5, 0.13, 0.026).paint(cv)
        if t >= 5:
            L.rune_glow(cv, np.clip(ellipse_mask(R, 0.5, 0.37, 0.06, 0.06) - ellipse_mask(R, 0.5, 0.37, 0.048, 0.048), 0, 1))
    sparkles(cv, t, seed)
    return cv


def gloves(cls, t, seed):
    L = Look(cls, t, seed)
    palm = [(0.36, 0.62), (0.34, 0.4), (0.4, 0.36), (0.66, 0.36), (0.7, 0.44), (0.68, 0.62)]
    fingers = []
    for i, (x, top) in enumerate(((0.39, 0.14), (0.47, 0.1), (0.55, 0.12), (0.63, 0.18))):
        fingers.append(pm([(x - 0.036, 0.4), (x - 0.034, top + 0.03), (x, top), (x + 0.034, top + 0.03), (x + 0.036, 0.4)]))
    thumb = pm([(0.36, 0.56), (0.24, 0.46), (0.2, 0.38), (0.25, 0.34), (0.34, 0.42), (0.4, 0.46)])
    flare = 0.3 if cls == "Mage" else 0.24
    cuff_pts = [(0.3, 0.6), (0.72, 0.6)] + list(curve((0.72, 0.6), (0.74, 0.78), (0.51 + flare + 0.06, 0.9), 8))[1:] +         list(curve((0.51 + flare + 0.06, 0.9), (0.51, 1.0), (0.51 - flare - 0.06, 0.9), 12))[1:] +         list(curve((0.51 - flare - 0.06, 0.9), (0.28, 0.78), (0.3, 0.6), 8))[1:]
    hand = np.maximum(pm(palm), thumb)
    for f in fingers:
        hand = np.maximum(hand, f)
    cuff = pm(cuff_pts)
    cv = start(t, np.maximum(hand, cuff))
    if cls == "Rogue":
        cut = pm([(0, 0), (1, 0), (1, 0.27), (0, 0.27)])
        skin = hand * cut
        Part(skin, "matte", "#d8a47c", bevel=8, strength=2, spec=0.2).paint(cv)
        L.main(np.clip(hand - cut, 0, 1), bevel=14, strength=2.0).paint(cv)
    elif cls == "Warrior":
        for f in fingers:
            L.main(f, bevel=10, strength=2.6).paint(cv)
            for k in (0.2, 0.28):
                cv.over(np.zeros(3, np.float32), line_mask(R, [(0.3, k + 0.02), (0.7, k)], 0.008) * f * 0.6)
        L.main(thumb, bevel=10, strength=2.6).paint(cv)
        L.main(pm(palm), bevel=18, strength=2.4).paint(cv)
        knuck = pm([(0.34, 0.38), (0.68, 0.38), (0.68, 0.45), (0.34, 0.45)])
        L.trim_part(knuck, outline=2).paint(cv)
    else:
        for f in fingers:
            L.main(f, bevel=10).paint(cv)
        L.main(thumb, bevel=10).paint(cv)
        L.main(pm(palm), bevel=16).paint(cv)
    if cls == "Warrior":
        L.main(cuff, bevel=16, strength=2.4).paint(cv)
        inner = pm([(0.51 + (x - 0.51) * 0.86, 0.62 + (y - 0.6) * 0.84) for x, y in cuff_pts])
        L.trim_part(np.clip(cuff - inner, 0, 1), outline=0).paint(cv)
    elif cls == "Rogue":
        L.main(cuff, bevel=14).paint(cv)
        for y in (0.7, 0.82):
            strap = pm([(0.2, y), (0.82, y), (0.82, y + 0.04), (0.2, y + 0.04)]) * cuff
            Part(strap, "matte", "#1c1410", bevel=3, outline=1.5).paint(cv)
            studs(cv, L, [(0.62, y + 0.02)], 0.013)
    elif cls == "Mage":
        L.main(cuff, bevel=16).paint(cv)
        hem = np.clip(cuff - pm([(0.51 + (x - 0.51) * 1.1, y - 0.06) for x, y in cuff_pts]), 0, 1)
        if t >= 2:
            L.trim_part(hem, bevel=3, outline=0).paint(cv)
        L.gem_part(0.51, 0.7, 0.03 + 0.003 * t).paint(cv) if t >= 2 else None
    else:
        L.cloth(cuff).paint(cv)
        L.trim_part(pm([(0.3, 0.6), (0.72, 0.6), (0.73, 0.66), (0.29, 0.66)]), outline=2).paint(cv)
        mark = star_mark(0.51, 0.78, 0.075)
        Part(mark, "matte", TABARD_MARK[t], bevel=3, outline=1.5).paint(cv)
    if t >= 4 and cls != "Mage":
        L.gem_part(0.51, 0.5, 0.03).paint(cv)
    if t >= 5:
        L.rune_glow(cv, np.maximum(line_mask(R, [(0.4, 0.8), (0.46, 0.72)], 0.011), line_mask(R, [(0.62, 0.8), (0.56, 0.72)], 0.011)))
    sparkles(cv, t, seed)
    return cv


def boots(cls, t, seed):
    L = Look(cls, t, seed)
    if cls == "Mage":
        shaft = [(0.36, 0.14), (0.62, 0.14), (0.62, 0.62), (0.8, 0.7), (0.94, 0.62), (0.9, 0.8), (0.74, 0.88), (0.34, 0.88)]
    elif cls == "Rogue":
        shaft = [(0.34, 0.06), (0.64, 0.06), (0.62, 0.62), (0.84, 0.72), (0.88, 0.86), (0.34, 0.88)]
    else:
        shaft = [(0.32, 0.1), (0.64, 0.1), (0.64, 0.6), (0.82, 0.68), (0.9, 0.86), (0.32, 0.88)]
    mask = pm(shaft)
    sole = pm([(0.3, 0.86), (0.92, 0.86), (0.9, 0.93), (0.3, 0.93)])
    cv = start(t, np.maximum(mask, sole))
    Part(sole, "matte", "#241a14" if t < 6 else "#d8ccb0", bevel=4, outline=3, spec=0.2).paint(cv)
    if cls == "Priest":
        L.main(mask, bevel=18).paint(cv)
        wrap = pm([(0.3, 0.08), (0.66, 0.08), (0.66, 0.4), (0.3, 0.44)])
        L.cloth(wrap).paint(cv)
        L.trim_part(pm([(0.3, 0.4), (0.66, 0.37), (0.66, 0.43), (0.3, 0.46)]), outline=2).paint(cv)
        toe = pm([(0.6, 0.62), (0.82, 0.69), (0.9, 0.86), (0.6, 0.86)])
        Part(toe, "metal", L.trim if t >= 3 else L.metal, bevel=12, strength=2.6).paint(cv)
    else:
        L.main(mask, bevel=20, strength=2.2).paint(cv)
    if cls == "Warrior":
        for y in (0.3, 0.46, 0.62):
            cv.over(np.zeros(3, np.float32), line_mask(R, [(0.33, y), (0.63, y)], 0.01) * mask * 0.6)
        knee = pm([(0.28, 0.06), (0.68, 0.06), (0.66, 0.2), (0.3, 0.2)])
        L.main(knee, bevel=12, strength=2.6).paint(cv)
        L.trim_part(np.clip(knee - pm([(0.31, 0.09), (0.65, 0.09), (0.64, 0.17), (0.32, 0.17)]), 0, 1), outline=0).paint(cv)
        toe = pm([(0.62, 0.64), (0.8, 0.7), (0.88, 0.84), (0.62, 0.84)])
        L.trim_part(np.clip(toe - pm([(0.64, 0.68), (0.79, 0.73), (0.85, 0.82), (0.64, 0.82)]), 0, 1), outline=0).paint(cv)
    elif cls == "Rogue":
        cuff = pm([(0.3, 0.04), (0.68, 0.04), (0.66, 0.16), (0.32, 0.16)])
        L.main(cuff, bevel=8).paint(cv)
        for y in (0.3, 0.46, 0.62):
            strap = pm([(0.33, y), (0.63, y - 0.02), (0.63, y + 0.02), (0.33, y + 0.04)])
            Part(strap, "matte", "#1c1410", bevel=3, outline=1.5).paint(cv)
            studs(cv, L, [(0.5, y + 0.01)], 0.013)
    elif cls == "Mage":
        hem = pm([(0.34, 0.12), (0.64, 0.12), (0.64, 0.2), (0.34, 0.2)])
        L.trim_part(hem, outline=2).paint(cv) if t >= 2 else Part(hem, "matte", "#3a2e24", bevel=3, outline=2).paint(cv)
        curl = line_mask(R, [(0.9, 0.66), (0.95, 0.58), (0.9, 0.54)], 0.02)
        L.trim_part(curl, bevel=2, outline=2).paint(cv)
    if t >= 3:
        L.gem_part(0.48, 0.2 if cls != "Rogue" else 0.1, 0.028).paint(cv)
    if t >= 5:
        L.rune_glow(cv, line_mask(R, [(0.44, 0.52), (0.48, 0.6), (0.52, 0.52)], 0.011))
    sparkles(cv, t, seed)
    return cv


SLOTS = {"Helmet": helmet, "Pauldron": chest, "Pads": legs, "Gloves": gloves, "Boots": boots}


def armor_icon(cls, slot, t, seed):
    return SLOTS[slot](cls, t, seed)
