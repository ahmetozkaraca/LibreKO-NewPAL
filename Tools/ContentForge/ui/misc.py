"""Accessories, consumables, materials, quest and system item icons."""
import math

import numpy as np

from paint import Part, blur, curve, ellipse_mask, glow, grid, line_mask, poly_mask, rgb, ribbon, ring_mask, value_noise
from style import R, background, halo, shadow, sparkle, sparkles

ROLE_GEM = {"Attack": "#ff3048", "Defence": "#3a8cff"}


def pm(pts):
    return poly_mask(R, pts)


def em(cx, cy, rx, ry=None):
    return ellipse_mask(R, cx, cy, rx, rx if ry is None else ry)


def start(t, mask):
    cv = background(t)
    halo(cv, t)
    shadow(cv, mask)
    return cv


def metal_for(t):
    return {1: "#9a948c", 2: "#d0d6de", 3: "#d4dbe2", 4: "#f0bf4c", 5: "#f0b040", 6: "#fff0b0"}[t]


def star_pts(cx, cy, r, inner=0.42, n=5, rot=-math.pi / 2):
    pts = []
    for i in range(n * 2):
        a = rot + i * math.pi / n
        rr = r if i % 2 == 0 else r * inner
        pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr))
    return pts


def facet_gem(cv, cx, cy, r, color, t=2):
    body = pm([(cx, cy - r), (cx + r * 0.9, cy - r * 0.2), (cx + r * 0.55, cy + r * 0.85), (cx - r * 0.55, cy + r * 0.85),
               (cx - r * 0.9, cy - r * 0.2)])
    if t >= 4:
        glow(cv, body, rgb(color), 8, 0.7)
    Part(body, "gem", color, bevel=r * R * 0.55, profile="ridge", strength=5, outline=3).paint(cv)
    return body


def accessory_icon(slot, role, t):
    gem = ROLE_GEM[role]
    mcol = metal_for(t)
    if slot == "Ring":
        band_outer = em(0.5, 0.6, 0.28, 0.24)
        band_inner = em(0.5, 0.62, 0.2, 0.16)
        band = np.clip(band_outer - band_inner, 0, 1)
        setting = pm([(0.38, 0.4), (0.62, 0.4), (0.58, 0.26), (0.42, 0.26)])
        cv = start(t, np.maximum(band, setting))
        Part(band, "metal", mcol, bevel=12, strength=3.2, gloss=50).paint(cv)
        Part(setting, "metal", mcol, bevel=6, strength=3).paint(cv)
        facet_gem(cv, 0.5, 0.25, 0.11 + 0.01 * (t - 2), gem, t)
        if t >= 4:
            for s in (-1, 1):
                Part(em(0.5 + s * 0.2, 0.36, 0.03), "gem", "#f4f4ff", bevel=4, outline=2).paint(cv)
    elif slot == "Necklace":
        pts = curve((0.18, 0.12), (0.5, 0.95), (0.82, 0.12), 30)
        chain = np.zeros((R, R), np.float32)
        for i in range(0, 30, 2):
            x, y = pts[i]
            chain = np.maximum(chain, ring_mask(R, x, y, 0.022, 0.012))
        cv = start(t, chain)
        Part(chain, "metal", mcol, bevel=3, strength=3, outline=2.5).paint(cv)
        pend = pm([(0.5, 0.5), (0.62, 0.6), (0.5, 0.86), (0.38, 0.6)])
        Part(pend, "metal", mcol, bevel=8, strength=3).paint(cv)
        g = pm([(0.5, 0.55), (0.585, 0.62), (0.5, 0.8), (0.415, 0.62)])
        if t >= 4:
            glow(cv, g, rgb(gem), 8, 0.8)
        Part(g, "gem", gem, bevel=10, profile="ridge", strength=5, outline=2).paint(cv)
        if t >= 4:
            for s in (-1, 1):
                Part(em(0.5 + s * 0.15, 0.5, 0.025), "gem", gem, bevel=4, outline=2).paint(cv)
    elif slot == "Earring":
        cv = start(t, em(0.5, 0.5, 0.3))
        for s, dy in ((-1, 0.0), (1, 0.06)):
            x = 0.5 + s * 0.16
            hook = np.clip(ring_mask(R, x, 0.2 + dy, 0.07, 0.022) * pm([(0, 0), (1, 0), (1, 0.24 + dy), (0, 0.24 + dy)]), 0, 1)
            Part(hook, "metal", mcol, bevel=3, outline=2.5).paint(cv)
            link = line_mask(R, [(x + 0.07, 0.22 + dy), (x, 0.42 + dy)], 0.02)
            Part(link, "metal", mcol, bevel=3, outline=2.5).paint(cv)
            cap = em(x, 0.44 + dy, 0.045)
            Part(cap, "metal", mcol, bevel=5).paint(cv)
            drop = pm([(x, 0.44 + dy), (x + 0.09, 0.64 + dy), (x, 0.82 + dy), (x - 0.09, 0.64 + dy)])
            if t >= 4:
                glow(cv, drop, rgb(gem), 7, 0.7)
            Part(drop, "gem", gem, bevel=11, profile="ridge", strength=5, outline=3).paint(cv)
    else:
        strap = pm(ribbon(curve((0.04, 0.42), (0.5, 0.72), (0.96, 0.42), 20), [0.085] * 20))
        cv = start(t, strap)
        Part(strap, "matte", "#4a2e1c" if t < 4 else "#2a1a18", bevel=8, strength=2.4,
             tex=0.8 + 0.3 * value_noise(R, 12, 3, 2), spec=0.3).paint(cv)
        stitch = np.clip(pm(ribbon(curve((0.04, 0.42), (0.5, 0.72), (0.96, 0.42), 20), [0.07] * 20)) -
                         pm(ribbon(curve((0.04, 0.42), (0.5, 0.72), (0.96, 0.42), 20), [0.062] * 20)), 0, 1)
        cv.over(rgb("#c8a878"), stitch * 0.6)
        buckle = pm([(0.34, 0.4), (0.66, 0.4), (0.7, 0.58), (0.66, 0.78), (0.34, 0.78), (0.3, 0.58)])
        Part(buckle, "metal", mcol, bevel=10, strength=3).paint(cv)
        facet_gem(cv, 0.5, 0.58, 0.1 + 0.01 * (t - 2), gem, t)
        if t >= 4:
            for x in (0.18, 0.82):
                Part(em(x, 0.52, 0.025), "metal", mcol, bevel=3, outline=1.5).paint(cv)
    sparkles(cv, t, 5)
    return cv


def flask(cv, liquid, rank, glow_col=None):
    cx = 0.5
    size = 0.2 + 0.025 * rank
    by = 0.62
    body = em(cx, by, size, size * 0.95)
    if rank >= 3:
        body = np.maximum(body, pm([(cx - size * 0.95, by), (cx, by - size * 1.25), (cx + size * 0.95, by)]))
    neck = pm([(cx - 0.055, by - size - 0.14), (cx + 0.055, by - size - 0.14), (cx + 0.065, by - size * 0.7),
               (cx - 0.065, by - size * 0.7)])
    lip = pm([(cx - 0.08, by - size - 0.16), (cx + 0.08, by - size - 0.16), (cx + 0.08, by - size - 0.12),
              (cx - 0.08, by - size - 0.12)])
    cork = pm([(cx - 0.05, by - size - 0.25), (cx + 0.05, by - size - 0.25), (cx + 0.045, by - size - 0.15),
               (cx - 0.045, by - size - 0.15)])
    glass = np.maximum(body, neck)
    shadow(cv, np.maximum(glass, cork))
    if glow_col:
        glow(cv, body, rgb(glow_col), 12, 0.35 + 0.15 * rank)
    Part(glass, "flat", "#1a2226", bevel=4, outline=4).paint(cv)
    x, y = grid(R)
    level = by - size * (0.35 if rank < 3 else 0.55)
    fill = body * np.clip((y - level) * R / 2, 0, 1)
    Part(fill, "gem", liquid, bevel=size * R * 0.8, outline=0).paint(cv)
    surf = np.clip(1 - np.abs(y - level) * R / 2.5, 0, 1) * body
    cv.add(rgb(liquid) * 0.6 + 0.3, surf * 0.8)
    inner_glass = np.clip(glass - fill, 0, 1)
    cv.over(rgb("#9fc4d0"), inner_glass * 0.18)
    hl = em(cx - size * 0.45, by - size * 0.35, size * 0.16, size * 0.34)
    cv.add(np.ones(3, np.float32), blur(hl, 2) * 0.75)
    cv.add(np.ones(3, np.float32), line_mask(R, [(cx - 0.035, by - size - 0.12), (cx - 0.035, by - size * 0.75)], 0.012) * 0.4)
    Part(lip, "metal", "#c9ccd2" if rank < 3 else "#f0bf4c", bevel=3, outline=2.5).paint(cv)
    Part(cork, "matte", "#9a6a3c", bevel=5, outline=3, tex=0.8 + 0.3 * value_noise(R, 10, rank, 2)).paint(cv)
    if rank >= 2:
        label = pm([(cx - size * 0.55, by + size * 0.05), (cx + size * 0.55, by + size * 0.05),
                    (cx + size * 0.5, by + size * 0.45), (cx - size * 0.5, by + size * 0.45)])
        if rank >= 3:
            Part(label, "matte", "#e8dcc0", bevel=3, outline=2.5, spec=0.1).paint(cv)
            Part(pm(star_pts(cx, by + size * 0.25, size * 0.16, 0.45)), "metal", "#d8a038", bevel=2, outline=1.2).paint(cv)
        else:
            Part(label, "matte", "#d8ccb0", bevel=3, outline=2.5, spec=0.1).paint(cv)
    if rank >= 3:
        wire = line_mask(R, [(cx - 0.07, by - size - 0.09), (cx + 0.07, by - size - 0.09)], 0.016)
        Part(wire, "metal", "#f0bf4c", bevel=2, outline=2).paint(cv)
    return body


def potion_icon(kind, rank):
    liquid = {"HP": ["#d01c24", "#e8202c", "#ff2a3a", "#ff4a5a"], "MP": ["#1a4ad8", "#2266ff", "#3a86ff", "#58a6ff"]}[kind][rank - 1]
    glow_col = "#ff3040" if kind == "HP" else "#3a90ff"
    t = rank
    cv = background(t)
    halo(cv, t, color=glow_col, scale=0.8)
    flask(cv, liquid, rank, glow_col if rank >= 2 else None)
    if rank == 4:
        for i, (x, y) in enumerate(((0.28, 0.32), (0.74, 0.38), (0.7, 0.8))):
            sparkle(cv, x, y, 0.05, "#fff4f4" if kind == "HP" else "#e8f4ff", 0.9)
    return cv


def scroll(cv, paper="#e8d8b0", ribbon_col="#b02028", seal_col=None, emblem=None, emblem_col="#b02028"):
    body = pm([(0.22, 0.24), (0.78, 0.24), (0.78, 0.8), (0.22, 0.8)])
    roll_t = pm([(0.16, 0.16), (0.84, 0.16), (0.84, 0.28), (0.16, 0.28)])
    roll_b = pm([(0.16, 0.76), (0.84, 0.76), (0.84, 0.88), (0.16, 0.88)])
    allm = np.maximum(body, np.maximum(roll_t, roll_b))
    shadow(cv, allm)
    tex = 0.82 + 0.25 * value_noise(R, 12, 4, 3)
    Part(body, "matte", paper, bevel=10, strength=1.2, tex=tex, spec=0.05).paint(cv)
    for m in (roll_t, roll_b):
        Part(m, "matte", paper, bevel=12, strength=2.6, tex=tex, spec=0.15).paint(cv)
        ends = m * (pm([(0.1, 0), (0.2, 0), (0.2, 1), (0.1, 1)]) + pm([(0.8, 0), (0.9, 0), (0.9, 1), (0.8, 1)]))
        cv.over(rgb("#6a4a2a"), np.clip(ends, 0, 1) * 0.55)
    lines = np.zeros((R, R), np.float32)
    for yy in (0.36, 0.44, 0.52, 0.6, 0.68):
        lines = np.maximum(lines, line_mask(R, [(0.3, yy), (0.7 - (0.1 if yy > 0.6 else 0), yy)], 0.012))
    cv.over(rgb("#5a4028"), lines * 0.35)
    if emblem is not None:
        cv.over(rgb("#000000"), blur(emblem, 3) * 0.4)
        Part(emblem, "metal", emblem_col, bevel=6, strength=3, outline=3).paint(cv)
    if seal_col:
        seal = em(0.66, 0.78, 0.085)
        rib = np.maximum(pm([(0.6, 0.8), (0.64, 0.8), (0.6, 0.97), (0.56, 0.94)]), pm([(0.68, 0.8), (0.72, 0.8), (0.76, 0.94), (0.72, 0.97)]))
        Part(rib, "matte", ribbon_col, bevel=3, outline=2.5, spec=0.3).paint(cv)
        Part(seal, "matte", seal_col, bevel=10, strength=2.5, outline=3, spec=0.45, gloss=20).paint(cv)
        cv.over(rgb(seal_col) * 0.6, ring_mask(R, 0.66, 0.78, 0.05, 0.012))
    return allm


def shield_emblem(cx, cy, r):
    return pm(list(curve((cx - r, cy - r), (cx, cy - r * 1.2), (cx + r, cy - r), 6)) + list(curve((cx + r, cy - r), (cx + r, cy + r * 0.4), (cx, cy + r * 1.2), 8))[1:] +
              list(curve((cx, cy + r * 1.2), (cx - r, cy + r * 0.4), (cx - r, cy - r), 8))[1:])


def sword_emblem(cx, cy, r):
    return np.maximum(pm([(cx - 0.03, cy + r * 0.5), (cx - 0.03, cy - r * 0.9), (cx, cy - r * 1.2), (cx + 0.03, cy - r * 0.9), (cx + 0.03, cy + r * 0.5)]),
                      np.maximum(pm([(cx - r * 0.6, cy + r * 0.45), (cx + r * 0.6, cy + r * 0.45), (cx + r * 0.6, cy + r * 0.6), (cx - r * 0.6, cy + r * 0.6)]),
                                 pm([(cx - 0.022, cy + r * 0.6), (cx + 0.022, cy + r * 0.6), (cx + 0.022, cy + r * 1.1), (cx - 0.022, cy + r * 1.1)])))


def heart_emblem(cx, cy, r):
    return np.maximum(np.maximum(em(cx - r * 0.5, cy - r * 0.2, r * 0.55), em(cx + r * 0.5, cy - r * 0.2, r * 0.55)),
                      pm([(cx - r * 1.02, cy - r * 0.05), (cx + r * 1.02, cy - r * 0.05), (cx, cy + r * 1.1)]))


def swirl_emblem(cx, cy, r):
    pts = [(cx + math.cos(a) * r * (0.15 + a / 12), cy + math.sin(a) * r * (0.15 + a / 12)) for a in np.linspace(0, 10.5, 40)]
    return line_mask(R, pts, 0.03)


def buff_scroll_icon(use):
    emb, col, t = {"Armor": (shield_emblem(0.5, 0.5, 0.13), "#6aa8ff", 3), "Attack": (sword_emblem(0.5, 0.5, 0.14), "#ff5a4a", 3),
                   "HP": (heart_emblem(0.5, 0.5, 0.12), "#5ae07a", 3)}[use]
    cv = background(t)
    glow(cv, emb, rgb(col), 14, 0.6)
    scroll(cv, emblem=emb, emblem_col=col, seal_col="#a01c24")
    return cv


def town_scroll_icon():
    cv = background(2, "#2a6a5a")
    emb = swirl_emblem(0.5, 0.5, 0.17)
    scroll(cv, emblem=emb, emblem_col="#6af0c8", seal_col="#1c6a5a", ribbon_col="#1c4a40")
    glow(cv, emb, rgb("#6af0c8"), 6, 0.5)
    return cv


def upgrade_scroll_icon(level):
    conf = {"low": (1, "#e0cfa4", "#6a4a2a", "#7a5a3a", None), "middle": (3, "#e6dcc0", "#2a5ab0", "#2a4a90", None),
            "high": (4, "#efe4c8", "#7a2aa0", "#6a1a8c", "#f0bf4c"), "blessed": (6, "#fff6dc", "#e8b030", "#c89020", "#fff0a0")}[level]
    t, paper, rib, seal, glowc = conf
    cv = background(t)
    halo(cv, t)
    rune = np.maximum(line_mask(R, [(0.5, 0.36), (0.5, 0.66)], 0.03),
                      np.maximum(line_mask(R, [(0.4, 0.44), (0.5, 0.36), (0.6, 0.44)], 0.028),
                                 line_mask(R, [(0.42, 0.58), (0.58, 0.58)], 0.026)))
    col = {"low": "#b07a3a", "middle": "#4a8aff", "high": "#c070ff", "blessed": "#ffd24a"}[level]
    scroll(cv, paper=paper, ribbon_col=rib, seal_col=seal, emblem=rune, emblem_col=col)
    if glowc:
        glow(cv, rune, rgb(glowc), 6, 0.9)
    if level == "blessed":
        for x, y in ((0.2, 0.14), (0.84, 0.24), (0.86, 0.9)):
            sparkle(cv, x, y, 0.06, "#fff6c0", 1.0)
    return cv


def crystal_shard(cv, cx, cy, s, color, t=3, tilt=0.0):
    pts = [(0, -1.0), (0.42, -0.35), (0.34, 0.9), (-0.3, 0.85), (-0.45, -0.3)]
    c, sn = math.cos(tilt), math.sin(tilt)
    tp = [(cx + (x * c - y * sn) * s, cy + (x * sn + y * c) * s) for x, y in pts]
    m = pm(tp)
    glow(cv, m, rgb(color), 10, 0.8)
    Part(m, "gem", color, bevel=s * R * 0.35, profile="ridge", strength=6, outline=3).paint(cv)
    facet = pm([tp[0], tp[1], (cx + (0.05 * c) * s, cy + (0.05 * sn + 0.1) * s)])
    cv.add(np.ones(3, np.float32), facet * 0.25)
    return m


def trina_icon():
    cv = background(4, "#1f6a3a")
    halo(cv, 4, color="#7affa0")
    crystal_shard(cv, 0.5, 0.52, 0.32, "#52e07a", tilt=0.35)
    crystal_shard(cv, 0.3, 0.7, 0.14, "#3ac060", tilt=-0.5)
    sparkle(cv, 0.72, 0.26, 0.06, "#e0ffe8", 1.0)
    return cv


def arrow_icon():
    cv = background(2)
    ms = []
    for i, dx in enumerate((-0.08, 0.0, 0.08)):
        a0 = (0.22 + dx, 0.86 - dx * 0.2)
        a1 = (0.8 + dx, 0.2 - dx * 0.2)
        shaft = line_mask(R, [a0, a1], 0.028)
        d = np.array(a1) - np.array(a0)
        d = d / np.linalg.norm(d)
        nrm = np.array([-d[1], d[0]])
        tip = np.array(a1) + d * 0.1
        head = pm([tuple(np.array(a1) + nrm * 0.045), tuple(tip), tuple(np.array(a1) - nrm * 0.045)])
        f0 = np.array(a0)
        fl = pm([tuple(f0 + nrm * 0.05), tuple(f0 + d * 0.12 + nrm * 0.05), tuple(f0 + d * 0.16), tuple(f0 + d * 0.12 - nrm * 0.05), tuple(f0 - nrm * 0.05)])
        ms.append((shaft, head, fl))
    shadow(cv, np.maximum.reduce([np.maximum.reduce(m) for m in ms]))
    for shaft, head, fl in ms:
        Part(shaft, "matte", "#a07a4a", bevel=4, outline=3, tex=0.85 + 0.25 * value_noise(R, 8, 2, 2)).paint(cv)
        Part(fl, "matte", "#d8d0c0", bevel=3, outline=3, spec=0.1).paint(cv)
        Part(head, "metal", "#c9ced6", bevel=5, outline=3).paint(cv)
    band = line_mask(R, [(0.36, 0.56), (0.52, 0.72)], 0.05)
    Part(band, "matte", "#6a2a1a", bevel=4, outline=2.5).paint(cv)
    return cv


REAGENT_HUES = ["#ff7a2a", "#6ac8ff", "#ffe04a", "#c070ff", "#ff3a5a", "#5ae0a0", "#f4f4ff"]


def reagent_icon(cls, index):
    hue = REAGENT_HUES[index % len(REAGENT_HUES)]
    if cls == "Mage":
        cv = background(3, "#2a2a6a")
        crystal_shard(cv, 0.5, 0.5, 0.3, hue, tilt=0.2)
        rune = em(0.5, 0.52, 0.04)
        cv.add(np.ones(3, np.float32), blur(rune, 3) * 0.6)
    elif cls == "Rogue":
        cv = background(3, "#2a4a2a")
        vial = pm([(0.42, 0.2), (0.58, 0.2), (0.58, 0.34), (0.68, 0.46), (0.68, 0.84), (0.32, 0.84), (0.32, 0.46), (0.42, 0.34)])
        shadow(cv, vial)
        Part(vial, "flat", "#101814", bevel=3, outline=4).paint(cv)
        x, y = grid(R)
        fill = vial * np.clip((y - 0.5) * R / 2, 0, 1)
        Part(fill, "gem", hue, bevel=14, outline=0).paint(cv)
        cv.over(rgb("#a0c0b0"), np.clip(vial - fill, 0, 1) * 0.2)
        cv.add(np.ones(3, np.float32), em(0.4, 0.62, 0.025, 0.1) * 0.6)
        Part(pm([(0.4, 0.12), (0.6, 0.12), (0.6, 0.22), (0.4, 0.22)]), "matte", "#3a2a20", bevel=4, outline=3).paint(cv)
        skull = np.maximum(em(0.5, 0.64, 0.07, 0.06), pm([(0.46, 0.66), (0.54, 0.66), (0.54, 0.74), (0.46, 0.74)]))
        cv.over(rgb("#e8e4d4"), skull * 0.9)
        cv.over(rgb("#101010"), np.maximum(em(0.475, 0.64, 0.016), em(0.525, 0.64, 0.016)))
    elif cls == "Priest":
        cv = background(3, "#6a5a2a")
        candle = pm([(0.4, 0.4), (0.6, 0.4), (0.6, 0.84), (0.4, 0.84)])
        base = em(0.5, 0.86, 0.2, 0.06)
        flame = pm([(0.5, 0.14), (0.56, 0.28), (0.53, 0.38), (0.47, 0.38), (0.44, 0.28)])
        shadow(cv, np.maximum(candle, base))
        glow(cv, flame, rgb(hue), 14, 1.0)
        Part(base, "metal", "#f0bf4c", bevel=6, outline=3).paint(cv)
        Part(candle, "matte", "#f4ecd8", bevel=10, strength=2, outline=3, spec=0.2).paint(cv)
        cv.add(rgb(hue), flame * 0.9)
        cv.add(np.ones(3, np.float32), pm([(0.5, 0.24), (0.52, 0.32), (0.5, 0.37), (0.48, 0.32)]) * 0.9)
        Part(pm(star_pts(0.5, 0.6, 0.06, 0.45)), "metal", hue, bevel=3, outline=2).paint(cv)
    else:
        cv = background(3, "#5a3a2a")
        stone = pm([(0.26, 0.3), (0.5, 0.18), (0.76, 0.32), (0.78, 0.7), (0.52, 0.84), (0.24, 0.7)])
        shadow(cv, stone)
        Part(stone, "matte", "#7a7470", bevel=16, strength=2.4, outline=4, tex=0.8 + 0.3 * value_noise(R, 10, index, 3), spec=0.2).paint(cv)
        rune = np.maximum(line_mask(R, [(0.42, 0.34), (0.58, 0.5), (0.42, 0.66)], 0.03), line_mask(R, [(0.56, 0.36), (0.56, 0.66)], 0.03))
        glow(cv, rune, rgb(hue), 5, 1.0)
        cv.over(rgb(hue), rune)
    return cv


def pouch(cv, color, tag_col="#e8dcc0"):
    bag = pm(list(curve((0.36, 0.36), (0.1, 0.6), (0.28, 0.88), 10)) + list(curve((0.28, 0.88), (0.5, 0.95), (0.72, 0.88), 8))[1:] +
             list(curve((0.72, 0.88), (0.9, 0.6), (0.64, 0.36), 10))[1:])
    neck = pm([(0.38, 0.26), (0.62, 0.26), (0.66, 0.38), (0.34, 0.38)])
    top = pm([(0.34, 0.16), (0.5, 0.24), (0.66, 0.16), (0.64, 0.28), (0.36, 0.28)])
    allm = np.maximum.reduce([bag, neck, top])
    shadow(cv, allm)
    tex = 0.8 + 0.3 * value_noise(R, 12, 9, 3)
    Part(top, "matte", color, bevel=6, outline=3, tex=tex, spec=0.15).paint(cv)
    Part(bag, "matte", color, bevel=26, strength=2.2, outline=4, tex=tex, spec=0.15).paint(cv)
    Part(neck, "matte", color, bevel=6, outline=3, tex=tex, spec=0.15).paint(cv)
    cord = line_mask(R, [(0.33, 0.36), (0.67, 0.34)], 0.03)
    Part(cord, "matte", "#c8a060", bevel=3, outline=2.5, spec=0.3).paint(cv)
    tag = pm([(0.62, 0.42), (0.84, 0.5), (0.8, 0.62), (0.58, 0.54)])
    Part(line_mask(R, [(0.6, 0.36), (0.66, 0.46)], 0.012), "matte", "#c8a060", bevel=2, outline=1.5).paint(cv)
    Part(tag, "matte", tag_col, bevel=4, outline=2.5, spec=0.1).paint(cv)
    Part(em(0.73, 0.52, 0.025), "gem", "#c83030", bevel=4, outline=1.5).paint(cv)


QUEST_HUES = ["#8a5a32", "#5a6a3a", "#3a5a7a", "#7a3a4a", "#6a5a8a", "#8a7a3a", "#3a7a6a", "#7a5a6a"]


def quest_required_icon(index):
    cv = background(1)
    pouch(cv, QUEST_HUES[index % len(QUEST_HUES)])
    return cv


def quest_reward_icon(index):
    hue = ["#f0bf4c", "#d8dce4", "#d8905a", "#8ad0ff"][index % 4]
    cv = background(4)
    halo(cv, 4)
    rib = np.maximum(pm([(0.36, 0.08), (0.48, 0.08), (0.5, 0.44), (0.4, 0.44)]), pm([(0.52, 0.08), (0.64, 0.08), (0.6, 0.44), (0.5, 0.44)]))
    medal = em(0.5, 0.62, 0.24)
    shadow(cv, np.maximum(rib, medal))
    Part(rib, "matte", ["#b02028", "#2a5ab0", "#2a8a4a", "#7a2aa0"][(index // 4) % 4], bevel=4, outline=3, spec=0.3).paint(cv)
    glow(cv, medal, rgb(hue), 10, 0.5)
    Part(medal, "metal", hue, bevel=18, strength=2.6, gloss=40).paint(cv)
    inner = np.clip(em(0.5, 0.62, 0.17) - em(0.5, 0.62, 0.15), 0, 1)
    cv.over(rgb(hue) * 0.5, inner)
    Part(pm(star_pts(0.5, 0.62, 0.12, 0.45)), "metal", hue, bevel=6, strength=3, outline=2.5).paint(cv)
    return cv


def quest_checked_icon(index):
    cv = background(2, "#5a4a3a")
    env = pm([(0.14, 0.28), (0.86, 0.28), (0.86, 0.76), (0.14, 0.76)])
    shadow(cv, env)
    Part(env, "matte", "#e8dcc0", bevel=8, strength=1.4, outline=4, tex=0.85 + 0.2 * value_noise(R, 10, index, 2), spec=0.05).paint(cv)
    cv.over(rgb("#8a7a5a"), line_mask(R, [(0.14, 0.28), (0.5, 0.56), (0.86, 0.28)], 0.014) * 0.7)
    cv.over(rgb("#8a7a5a"), line_mask(R, [(0.14, 0.76), (0.42, 0.5)], 0.01) * 0.5)
    cv.over(rgb("#8a7a5a"), line_mask(R, [(0.86, 0.76), (0.58, 0.5)], 0.01) * 0.5)
    seal = em(0.5, 0.56, 0.085)
    Part(seal, "matte", "#a01c24", bevel=10, strength=2.5, outline=3, spec=0.45, gloss=20).paint(cv)
    Part(pm(star_pts(0.5, 0.56, 0.045, 0.45)), "matte", "#6a0c14", bevel=2, outline=0).paint(cv)
    return cv


def coin_pile(cv, gold="#f0bf4c", count=6):
    coins = [(0.36, 0.74), (0.58, 0.76), (0.48, 0.66), (0.66, 0.62), (0.3, 0.6), (0.5, 0.5)][:count]
    for x, y in coins:
        edge = em(x, y + 0.03, 0.16, 0.08)
        face = em(x, y, 0.16, 0.08)
        Part(edge, "metal", "#a07818", bevel=4, outline=3).paint(cv)
        Part(face, "metal", gold, bevel=8, strength=2.5, outline=0).paint(cv)
        cv.over(rgb("#a07818"), np.clip(em(x, y, 0.11, 0.05) - em(x, y, 0.095, 0.04), 0, 1) * 0.6)


def system_icon(use):
    u = use
    if u == "Gold":
        cv = background(4, "#6a5a1a")
        coin_pile(cv)
    elif u == "Gold bar":
        cv = background(4, "#6a5a1a")
        halo(cv, 4)
        for dy, dx in ((0.12, -0.1), (0.12, 0.14), (-0.06, 0.02)):
            top = pm([(0.3 + dx, 0.5 + dy), (0.5 + dx, 0.5 + dy), (0.56 + dx, 0.62 + dy), (0.24 + dx, 0.62 + dy)])
            front = pm([(0.24 + dx, 0.62 + dy), (0.56 + dx, 0.62 + dy), (0.56 + dx, 0.72 + dy), (0.24 + dx, 0.72 + dy)])
            shadow(cv, np.maximum(top, front))
            Part(front, "metal", "#c8961c", bevel=4, outline=3).paint(cv)
            Part(top, "metal", "#ffd24a", bevel=6, strength=2.4, outline=3).paint(cv)
    elif u == "Experience":
        cv = background(3, "#2a5a8a")
        orb = em(0.5, 0.5, 0.26)
        glow(cv, orb, rgb("#8ae0ff"), 16, 1.0)
        Part(orb, "gem", "#5ac0ff", bevel=40, outline=4).paint(cv)
        Part(pm(star_pts(0.5, 0.5, 0.16, 0.45)), "metal", "#fff4c0", bevel=6, outline=2).paint(cv)
    elif u == "Premium experience":
        cv = background(6)
        halo(cv, 6)
        orb = em(0.5, 0.58, 0.22)
        glow(cv, orb, rgb("#ffe08a"), 14, 1.0)
        Part(orb, "gem", "#ffc84a", bevel=36, outline=4).paint(cv)
        crown = pm([(0.3, 0.3), (0.36, 0.14), (0.43, 0.24), (0.5, 0.08), (0.57, 0.24), (0.64, 0.14), (0.7, 0.3)])
        Part(crown, "metal", "#ffe28c", bevel=6, outline=3).paint(cv)
        Part(pm(star_pts(0.5, 0.58, 0.12, 0.45)), "metal", "#fffbe8", bevel=5, outline=2).paint(cv)
    elif u == "Quest count":
        cv = background(2)
        pole = pm([(0.3, 0.1), (0.35, 0.1), (0.35, 0.92), (0.3, 0.92)])
        flag = pm(list(curve((0.35, 0.14), (0.55, 0.06), (0.8, 0.18), 8)) + list(curve((0.8, 0.18), (0.72, 0.34), (0.8, 0.5), 6))[1:] +
                  list(curve((0.8, 0.5), (0.55, 0.4), (0.35, 0.5), 8))[1:])
        shadow(cv, np.maximum(pole, flag))
        Part(pole, "matte", "#8a6a44", bevel=4, outline=3).paint(cv)
        Part(flag, "matte", "#c82a30", bevel=10, strength=2, outline=3, spec=0.2).paint(cv)
        Part(pm(star_pts(0.56, 0.3, 0.07)), "metal", "#f0bf4c", bevel=3, outline=1.5).paint(cv)
    elif u == "Ladder point":
        cv = background(4)
        halo(cv, 4)
        wreath = np.zeros((R, R), np.float32)
        for s in (-1, 1):
            for k in range(7):
                a = math.pi / 2 + s * (0.4 + k * 0.33)
                x, y = 0.5 + math.cos(a) * 0.28, 0.54 + math.sin(a) * 0.28
                wreath = np.maximum(wreath, em(x, y, 0.05, 0.03))
        shadow(cv, wreath)
        Part(wreath, "metal", "#f0bf4c", bevel=5, outline=2.5).paint(cv)
        Part(pm(star_pts(0.5, 0.5, 0.15)), "metal", "#fff0b0", bevel=6, outline=3).paint(cv)
    elif u == "Random reward":
        cv = background(4, "#5a2a7a")
        top = pm([(0.5, 0.18), (0.82, 0.32), (0.5, 0.46), (0.18, 0.32)])
        left = pm([(0.18, 0.32), (0.5, 0.46), (0.5, 0.86), (0.18, 0.7)])
        right = pm([(0.5, 0.46), (0.82, 0.32), (0.82, 0.7), (0.5, 0.86)])
        shadow(cv, np.maximum.reduce([top, left, right]))
        Part(left, "matte", "#c8c0b0", bevel=6, outline=3, spec=0.3).paint(cv)
        Part(right, "matte", "#9a9288", bevel=6, outline=3, spec=0.3).paint(cv)
        Part(top, "matte", "#f0ece0", bevel=6, outline=3, spec=0.3).paint(cv)
        dots = np.maximum.reduce([em(0.5, 0.32, 0.035, 0.02), em(0.3, 0.52, 0.03), em(0.38, 0.66, 0.03), em(0.62, 0.56, 0.03), em(0.72, 0.5, 0.03), em(0.66, 0.7, 0.03)])
        cv.over(rgb("#1a1414"), dots)
    elif u == "Hunt":
        cv = background(3, "#5a2a1a")
        claws = np.maximum.reduce([pm(ribbon(curve((0.28 + i * 0.16, 0.16), (0.36 + i * 0.16, 0.5), (0.24 + i * 0.16, 0.86), 12),
                                                  [0.012 + 0.03 * math.sin(math.pi * k / 11) for k in range(12)])) for i in range(3)])
        glow(cv, claws, rgb("#ff5a3a"), 8, 0.6)
        Part(claws, "metal", "#e8e0d0", bevel=5, profile="ridge", outline=3).paint(cv)
    elif u == "Job change":
        cv = background(5)
        halo(cv, 5)
        arrow = pm([(0.5, 0.12), (0.8, 0.46), (0.62, 0.46), (0.62, 0.86), (0.38, 0.86), (0.38, 0.46), (0.2, 0.46)])
        shadow(cv, arrow)
        glow(cv, arrow, rgb("#ffb040"), 10, 0.7)
        Part(arrow, "metal", "#f0bf4c", bevel=12, strength=2.6, outline=4).paint(cv)
        Part(pm(star_pts(0.5, 0.6, 0.08)), "metal", "#fff0b0", bevel=3, outline=2).paint(cv)
    elif u == "Level up":
        cv = background(3)
        halo(cv, 4)
        for i, y in enumerate((0.56, 0.36)):
            chev = pm([(0.5, y - 0.2), (0.84, y + 0.12), (0.68, y + 0.2), (0.5, y + 0.02), (0.32, y + 0.2), (0.16, y + 0.12)])
            shadow(cv, chev)
            glow(cv, chev, rgb("#7affb0"), 8, 0.5)
            Part(chev, "metal", "#5ae08a" if i == 0 else "#b8ffd0", bevel=8, outline=3).paint(cv)
    elif u == "Skill":
        cv = background(3, "#2a3a7a")
        book = pm([(0.2, 0.22), (0.5, 0.28), (0.8, 0.22), (0.8, 0.8), (0.5, 0.86), (0.2, 0.8)])
        shadow(cv, book)
        Part(book, "matte", "#3a2a6a", bevel=10, strength=2, outline=4, spec=0.3).paint(cv)
        pages = pm([(0.24, 0.26), (0.5, 0.32), (0.76, 0.26), (0.76, 0.76), (0.5, 0.82), (0.24, 0.76)])
        Part(pages, "matte", "#efe4c8", bevel=6, strength=1.4, outline=2, spec=0.05).paint(cv)
        cv.over(rgb("#6a5a44"), line_mask(R, [(0.5, 0.32), (0.5, 0.82)], 0.012))
        st = pm(star_pts(0.37, 0.52, 0.1))
        glow(cv, st, rgb("#8ab0ff"), 6, 0.9)
        Part(st, "metal", "#6a9aff", bevel=4, outline=2).paint(cv)
        for yy in (0.44, 0.52, 0.6):
            cv.over(rgb("#8a7a5a"), line_mask(R, [(0.56, yy), (0.7, yy - 0.02)], 0.012) * 0.7)
    elif u == "Enemy kill count":
        cv = background(5)
        skull = np.maximum(em(0.5, 0.44, 0.24, 0.22), pm([(0.36, 0.56), (0.64, 0.56), (0.62, 0.8), (0.38, 0.8)]))
        shadow(cv, skull)
        Part(skull, "matte", "#e8e0cc", bevel=18, strength=2, outline=4, spec=0.3).paint(cv)
        eyes = np.maximum(em(0.41, 0.48, 0.065, 0.07), em(0.59, 0.48, 0.065, 0.07))
        cv.over(rgb("#140808"), eyes)
        glow(cv, eyes, rgb("#ff3a2a"), 4, 0.9)
        cv.over(rgb("#140808"), pm([(0.5, 0.56), (0.54, 0.64), (0.46, 0.64)]))
        for x in (0.43, 0.5, 0.57):
            cv.over(rgb("#3a2a20"), line_mask(R, [(x, 0.7), (x, 0.8)], 0.01))
    elif u == "Transport":
        cv = background(3, "#1a5a6a")
        ring = ring_mask(R, 0.5, 0.5, 0.26, 0.08)
        glow(cv, ring, rgb("#5af0ff"), 12, 1.0)
        Part(ring, "gem", "#4ad8ff", bevel=10, outline=3).paint(cv)
        sw = swirl_emblem(0.5, 0.5, 0.2)
        cv.add(rgb("#b0faff"), sw * 0.9)
    elif u == "War":
        cv = background(5)
        for s in (-1, 1):
            blade = pm(ribbon([(0.5 - s * 0.32, 0.86), (0.5 + s * 0.3, 0.14)], [0.035, 0.035]))
            tip = pm([(0.5 + s * 0.27, 0.19), (0.5 + s * 0.38, 0.06), (0.5 + s * 0.33, 0.22)])
            guard = pm(ribbon([(0.5 - s * 0.32, 0.64), (0.5 - s * 0.1, 0.8)], [0.02, 0.02]))
            shadow(cv, blade)
            Part(np.maximum(blade, tip), "metal", "#dde2e8", bevel=6, profile="ridge", outline=3).paint(cv)
            Part(guard, "metal", "#f0bf4c", bevel=4, outline=3).paint(cv)
    elif u == "Chat":
        cv = background(2)
        bub = np.maximum(em(0.5, 0.44, 0.34, 0.26), pm([(0.3, 0.6), (0.42, 0.66), (0.24, 0.86)]))
        shadow(cv, bub)
        Part(bub, "matte", "#f0ece0", bevel=16, strength=1.6, outline=4, spec=0.2).paint(cv)
        for x in (0.36, 0.5, 0.64):
            cv.over(rgb("#3a4a6a"), em(x, 0.44, 0.04))
    elif u == "Quest virtual base":
        cv = background(1)
        seal = em(0.5, 0.5, 0.26)
        shadow(cv, seal)
        Part(seal, "matte", "#8a6a44", bevel=16, strength=2, outline=4, spec=0.2).paint(cv)
        cv.over(rgb("#5a4028"), ring_mask(R, 0.5, 0.5, 0.18, 0.02))
    elif u == "Rename":
        cv = background(3, "#3a5a2a")
        scroll(cv, paper="#efe4c8", seal_col=None)
        quill = pm(ribbon(curve((0.3, 0.86), (0.6, 0.5), (0.86, 0.1), 14), [0.005 + 0.05 * math.sin(math.pi * min(1, k / 10)) ** 0.8 for k in range(14)]))
        shadow(cv, quill)
        Part(quill, "matte", "#f4f4f0", bevel=6, profile="ridge", outline=3, spec=0.2).paint(cv)
        cv.over(rgb("#8a8a88"), line_mask(R, [(0.3, 0.86), (0.84, 0.12)], 0.008) * quill)
    elif u == "King scepter":
        cv = background(6)
        halo(cv, 6)
        rod = pm(ribbon([(0.26, 0.9), (0.62, 0.36)], [0.028, 0.028]))
        head = em(0.68, 0.28, 0.1)
        crown = pm([(0.56, 0.22), (0.6, 0.06), (0.65, 0.16), (0.7, 0.02), (0.75, 0.16), (0.8, 0.06), (0.8, 0.26)])
        shadow(cv, np.maximum.reduce([rod, head, crown]))
        Part(rod, "metal", "#f0bf4c", bevel=5, outline=3).paint(cv)
        Part(crown, "metal", "#ffe28c", bevel=5, outline=3).paint(cv)
        glow(cv, head, rgb("#ff3a5a"), 8, 0.7)
        Part(head, "gem", "#e8203a", bevel=18, outline=3).paint(cv)
    elif u == "Item seal stone":
        cv = background(3, "#3a3a5a")
        stone = pm([(0.22, 0.34), (0.5, 0.2), (0.8, 0.34), (0.8, 0.72), (0.5, 0.86), (0.2, 0.72)])
        shadow(cv, stone)
        Part(stone, "matte", "#6a6e80", bevel=18, strength=2.2, outline=4, tex=0.8 + 0.3 * value_noise(R, 10, 21, 3), spec=0.25).paint(cv)
        shackle = np.clip(ring_mask(R, 0.5, 0.44, 0.1, 0.035) * pm([(0, 0), (1, 0), (1, 0.46), (0, 0.46)]), 0, 1)
        body = pm([(0.36, 0.46), (0.64, 0.46), (0.64, 0.7), (0.36, 0.7)])
        Part(shackle, "metal", "#c9ccd2", bevel=4, outline=3).paint(cv)
        Part(body, "metal", "#f0bf4c", bevel=8, outline=3).paint(cv)
        cv.over(rgb("#1a1208"), np.maximum(em(0.5, 0.55, 0.025), pm([(0.49, 0.56), (0.51, 0.56), (0.52, 0.64), (0.48, 0.64)])))
    elif u == "Emoticon skills":
        cv = background(2, "#6a5a1a")
        face = em(0.5, 0.5, 0.3)
        shadow(cv, face)
        Part(face, "matte", "#ffd24a", bevel=24, strength=2, outline=4, spec=0.35).paint(cv)
        cv.over(rgb("#3a2410"), np.maximum(em(0.4, 0.42, 0.035, 0.05), em(0.6, 0.42, 0.035, 0.05)))
        smile = np.clip(ring_mask(R, 0.5, 0.5, 0.17, 0.035) * pm([(0, 0.56), (1, 0.56), (1, 1), (0, 1)]), 0, 1)
        cv.over(rgb("#3a2410"), smile)
    elif u == "Golden pickaxe":
        cv = background(4, "#5a4a2a")
        haft = pm(ribbon([(0.24, 0.9), (0.62, 0.34)], [0.03, 0.03]))
        head = pm(ribbon(curve((0.3, 0.3), (0.62, 0.16), (0.9, 0.5), 14), [0.012 + 0.04 * math.sin(math.pi * k / 13) for k in range(14)]))
        shadow(cv, np.maximum(haft, head))
        Part(haft, "matte", "#7a5028", bevel=5, outline=3, tex=0.8 + 0.3 * value_noise(R, 8, 5, 2)).paint(cv)
        Part(head, "metal", "#f0bf4c", bevel=8, profile="ridge", outline=3).paint(cv)
    elif u == "Golden fishing rod":
        cv = background(3, "#1a4a6a")
        rod = pm(ribbon(curve((0.18, 0.9), (0.5, 0.4), (0.86, 0.12), 14), [0.03 - 0.02 * k / 13 for k in range(14)]))
        line = line_mask(R, [(0.86, 0.12), (0.8, 0.5), (0.72, 0.76)], 0.008)
        reel = em(0.3, 0.72, 0.06)
        shadow(cv, rod)
        cv.over(rgb("#e8e8e0"), line * 0.9)
        Part(rod, "metal", "#f0bf4c", bevel=5, outline=3).paint(cv)
        Part(reel, "metal", "#c9ccd2", bevel=6, outline=3).paint(cv)
        Part(pm([(0.7, 0.76), (0.74, 0.76), (0.74, 0.84), (0.68, 0.86)]), "metal", "#c9ccd2", bevel=2, outline=2).paint(cv)
    elif u == "Rainworm bait":
        cv = background(2, "#4a3a2a")
        tin = em(0.5, 0.62, 0.32, 0.2)
        rim = em(0.5, 0.52, 0.32, 0.12)
        shadow(cv, tin)
        Part(tin, "metal", "#9aa0a8", bevel=10, outline=4).paint(cv)
        Part(rim, "matte", "#3a2a1a", bevel=6, outline=2, tex=0.7 + 0.4 * value_noise(R, 14, 8, 2)).paint(cv)
        worm = pm(ribbon([(0.32 + 0.36 * k / 15, 0.5 - 0.12 * math.sin(k / 15 * math.pi * 2)) for k in range(16)], [0.03] * 16))
        Part(worm, "matte", "#d87a8a", bevel=5, outline=3, spec=0.4, gloss=20).paint(cv)
    elif u == "Premium pass":
        cv = background(6)
        halo(cv, 6)
        card = pm([(0.16, 0.26), (0.84, 0.2), (0.88, 0.74), (0.2, 0.8)])
        shadow(cv, card)
        glow(cv, card, rgb("#ffe08a"), 10, 0.6)
        Part(card, "metal", "#f0bf4c", bevel=10, strength=2.4, outline=4).paint(cv)
        inner = pm([(0.22, 0.31), (0.78, 0.26), (0.82, 0.69), (0.25, 0.74)])
        Part(inner, "matte", "#5a1a6a", bevel=8, strength=1.6, outline=2, spec=0.35, gloss=20).paint(cv)
        crown = pm([(0.34, 0.5), (0.38, 0.34), (0.45, 0.43), (0.52, 0.3), (0.59, 0.42), (0.66, 0.33), (0.68, 0.5)])
        Part(crown, "metal", "#ffe28c", bevel=5, outline=2.5).paint(cv)
        Part(pm([(0.33, 0.52), (0.69, 0.51), (0.69, 0.58), (0.33, 0.59)]), "metal", "#ffe28c", bevel=3, outline=2).paint(cv)
        for x in (0.38, 0.52, 0.64):
            Part(em(x, 0.555 - (x - 0.38) * 0.02, 0.018), "gem", "#ff4a6a", bevel=3, outline=1.2).paint(cv)
        sparkle(cv, 0.8, 0.16, 0.06, "#fff6c0", 1.0)
        sparkle(cv, 0.16, 0.84, 0.05, "#fff6c0", 0.9)
    else:
        raise ValueError(u)
    return cv


def quest_material_icon(index):
    hue = QUEST_HUES[index % len(QUEST_HUES)]
    cv = background(2, "#4a4a3a")
    box = pm([(0.2, 0.36), (0.5, 0.24), (0.8, 0.36), (0.8, 0.7), (0.5, 0.84), (0.2, 0.7)])
    shadow(cv, box)
    tex = 0.8 + 0.3 * value_noise(R, 12, 31 + index, 3)
    Part(box, "matte", hue, bevel=18, strength=2.0, outline=4, tex=tex, spec=0.15).paint(cv)
    top = pm([(0.2, 0.36), (0.5, 0.24), (0.8, 0.36), (0.5, 0.48)])
    cv.add(np.ones(3, np.float32), top * 0.12)
    cv.over(np.zeros(3, np.float32), line_mask(R, [(0.5, 0.48), (0.5, 0.84)], 0.01) * 0.35)
    twine = np.maximum.reduce([line_mask(R, [(0.35, 0.3), (0.65, 0.42), (0.65, 0.77)], 0.022),
                               line_mask(R, [(0.65, 0.3), (0.35, 0.42), (0.35, 0.77)], 0.022)])
    Part(twine, "matte", "#d8b878", bevel=3, outline=2, spec=0.3).paint(cv)
    knot = em(0.5, 0.36, 0.04, 0.03)
    Part(knot, "matte", "#d8b878", bevel=4, outline=2, spec=0.3).paint(cv)
    return cv
