"""Original tileable ground textures: RGB is sRGB albedo, alpha is a height used for blending."""
import numpy as np

from .noise import fbm, ridged, worley

SIZE = 512
_U, _V = np.meshgrid(np.arange(SIZE) / SIZE, np.arange(SIZE) / SIZE)


def pf(k, seed, octaves=4):
    return fbm(_U * k, _V * k, seed, octaves, period=k)


def pr(k, seed, octaves=4):
    return ridged(_U * k, _V * k, seed, octaves, period=k)


def cells(k, seed):
    return worley(_U * k, _V * k, seed, k)


def mix(a, b, t):
    t = np.clip(t, 0, 1)[..., None]
    return np.asarray(a, float) * (1 - t) + np.asarray(b, float) * t


def sm(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def unit(n):
    return np.clip(n * 0.5 + 0.5, 0, 1)


def grain(seed, amount):
    return 1.0 + amount * (pf(128, seed, 1) * 0.6 + pf(64, seed + 1, 2) * 0.4)


def grass(s):
    n1, n2 = pf(4, s, 5), pf(12, s + 1, 4)
    c = mix((0.22, 0.34, 0.12), (0.35, 0.47, 0.17), unit(n1 * 1.4))
    c = mix(c, (0.44, 0.45, 0.20), sm(0.1, 0.6, n2) * 0.45)
    blades = pf(96, s + 2, 2)
    c *= (0.82 + 0.34 * unit(blades * 1.5))[..., None]
    return c, 0.45 + 0.35 * unit(blades) + 0.2 * unit(n2)


def meadow(s):
    c, h = grass(s + 50)
    c = mix(c, (0.28, 0.42, 0.14), sm(0.0, 0.5, pf(8, s + 3)) * 0.5)
    f1, _, cid = cells(40, s + 4)
    flower = (f1 < 0.13) & (cid > 0.62)
    colors = np.where((cid < 0.75)[..., None], [0.93, 0.92, 0.85],
                      np.where((cid < 0.87)[..., None], [0.92, 0.80, 0.25], [0.62, 0.45, 0.80]))
    c = np.where(flower[..., None], colors * (1.05 - f1 * 2)[..., None], c)
    return c, np.where(flower, 0.95, h)


def dry_grass(s):
    n1, n2 = pf(4, s, 5), pf(10, s + 1, 4)
    c = mix((0.55, 0.48, 0.27), (0.69, 0.61, 0.37), unit(n1 * 1.3))
    c = mix(c, (0.52, 0.40, 0.26), sm(0.25, 0.55, n2) * 0.7)
    blades = pf(96, s + 2, 2)
    c *= (0.85 + 0.3 * unit(blades * 1.5))[..., None]
    return c, 0.4 + 0.4 * unit(blades) + 0.2 * unit(-n2)


def _pebbles(c, h, k, seed, color, density):
    f1, _, cid = cells(k, seed)
    peb = (f1 < 0.3) & (cid < density)
    shade = (1.15 - f1 * 1.6)[..., None]
    c = np.where(peb[..., None], np.asarray(color) * (0.85 + 0.3 * cid[..., None] / density) * shade, c)
    h = np.where(peb, 0.7 + 0.3 * (1 - f1 / 0.3), h)
    return c, h


def dirt(s):
    n1, n2 = pf(4, s, 5), pf(16, s + 1, 4)
    c = mix((0.40, 0.30, 0.19), (0.53, 0.41, 0.28), unit(n1 * 1.3))
    c *= grain(s + 2, 0.12)[..., None]
    h = 0.35 + 0.25 * unit(n2)
    return _pebbles(c, h, 36, s + 3, (0.47, 0.41, 0.33), 0.3)


def mud(s):
    n1 = pf(4, s, 5)
    c = mix((0.24, 0.19, 0.13), (0.33, 0.26, 0.18), unit(n1 * 1.2))
    c *= grain(s + 1, 0.06)[..., None]
    return c, 0.3 + 0.2 * unit(n1)


def cobble(s):
    f1, f2, cid = cells(9, s)
    edge = f2 - f1
    stone = sm(0.03, 0.12, edge)
    base = mix((0.47, 0.45, 0.42), (0.58, 0.52, 0.44), cid)
    base = base * (0.85 + 0.3 * unit(pf(24, s + 1, 3)))[..., None]
    base = base * (1.1 - 0.35 * f1)[..., None]
    mortar = mix((0.26, 0.23, 0.19), (0.34, 0.30, 0.24), unit(pf(32, s + 2, 2)))
    c = mix(mortar, base, stone)
    return c, stone * (0.55 + 0.45 * (1 - np.clip(f1, 0, 1)))


def paving(s):
    rows, cols = 6, 4
    y = _V * rows
    row = np.floor(y).astype(int)
    x = _U * cols + 0.5 * (row % 2)
    col = np.floor(x).astype(int) % cols
    fx, fy = x - np.floor(x), y - row
    gap = np.minimum(np.minimum(fx, 1 - fx) * (SIZE / cols), np.minimum(fy, 1 - fy) * (SIZE / rows))
    stone = sm(1.0, 3.0, gap)
    rng = np.random.default_rng(s)
    tone = rng.random((rows, cols))[row % rows, col]
    base = mix((0.60, 0.57, 0.52), (0.72, 0.68, 0.60), tone)
    base = base * (0.9 + 0.2 * unit(pf(16, s + 1, 3)))[..., None]
    crack = sm(0.93, 0.97, pr(6, s + 2, 3))
    base = base * (1 - 0.35 * crack)[..., None]
    c = mix((0.30, 0.28, 0.25), base, stone)
    return c, stone * (0.7 + 0.3 * tone) - 0.2 * crack


def _rocky(s, lo, hi, lichen):
    n = pf(3, s, 6)
    r = pr(6, s + 1, 4)
    c = mix(lo, hi, unit(n * 1.4))
    c *= grain(s + 2, 0.1)[..., None]
    crack = sm(0.82, 0.93, r)
    c = c * (1 - 0.45 * crack)[..., None]
    if lichen is not None:
        c = mix(c, lichen, sm(0.25, 0.6, pf(8, s + 3, 3)) * 0.45)
    return c, np.clip(0.55 + 0.4 * n - 0.4 * crack, 0, 1)


def rock(s):
    return _rocky(s, (0.38, 0.37, 0.35), (0.60, 0.58, 0.54), (0.44, 0.47, 0.32))


def cave_rock(s):
    return _rocky(s, (0.15, 0.14, 0.13), (0.30, 0.27, 0.25), None)


def red_rock(s):
    warp = pf(2, s, 3)
    t = np.sin(2 * np.pi * (_V * 7 + 0.35 * warp))
    c = mix((0.52, 0.27, 0.16), (0.74, 0.46, 0.28), unit(t + 0.4 * pf(6, s + 1)))
    c = mix(c, (0.80, 0.60, 0.42), sm(0.7, 0.95, t) * 0.4)
    crack = sm(0.84, 0.94, pr(5, s + 2, 4))
    c = c * (1 - 0.4 * crack)[..., None] * grain(s + 3, 0.08)[..., None]
    return c, np.clip(0.5 + 0.3 * t - 0.4 * crack, 0, 1)


def _sandy(s, lo, hi):
    n = pf(4, s, 5)
    ripple = np.sin(2 * np.pi * (_U * 9 + _V * 4 + 0.8 * pf(2, s + 1, 3)))
    c = mix(lo, hi, unit(n * 1.2))
    c *= (1 + 0.05 * ripple)[..., None] * grain(s + 2, 0.08)[..., None]
    return c, 0.4 + 0.15 * ripple + 0.2 * unit(n)


def sand(s):
    return _sandy(s, (0.76, 0.68, 0.52), (0.86, 0.79, 0.62))


def red_sand(s):
    return _sandy(s, (0.70, 0.43, 0.27), (0.81, 0.56, 0.36))


def cracked_earth(s):
    f1, f2, cid = cells(10, s)
    edge = f2 - f1
    plate = sm(0.02, 0.07, edge)
    c = mix((0.63, 0.50, 0.34), (0.76, 0.62, 0.45), cid * 0.6 + 0.4 * unit(pf(4, s + 1)))
    c *= grain(s + 2, 0.07)[..., None]
    c = mix((0.33, 0.25, 0.17), c, plate)
    return c, plate * (0.6 + 0.3 * cid)


def badland_dirt(s):
    n1 = pf(4, s, 5)
    c = mix((0.52, 0.49, 0.43), (0.66, 0.62, 0.55), unit(n1 * 1.3))
    c *= grain(s + 1, 0.1)[..., None]
    f1, f2, _ = cells(7, s + 4)
    crack = sm(0.05, 0.0, f2 - f1) * sm(0.2, 0.5, pf(3, s + 5))
    c = c * (1 - 0.4 * crack)[..., None]
    return _pebbles(c, 0.4 + 0.2 * unit(n1), 30, s + 3, (0.48, 0.46, 0.43), 0.3)


def gravel(s):
    f1, f2, cid = cells(26, s)
    stone = sm(0.02, 0.1, f2 - f1)
    base = mix((0.36, 0.35, 0.33), (0.58, 0.56, 0.52), cid) * (1.12 - 0.4 * f1)[..., None]
    c = mix((0.20, 0.19, 0.18), base, stone)
    return c, stone * (1 - np.clip(f1, 0, 1))


def snow(s):
    n1, n2 = pf(3, s, 5), pf(12, s + 1, 3)
    c = mix((0.80, 0.85, 0.92), (0.96, 0.97, 1.0), unit(n1 * 1.3))
    c = c * (0.97 + 0.03 * unit(n2))[..., None]
    rng = np.random.default_rng(s)
    sparkle = rng.random((SIZE, SIZE)) > 0.996
    c = np.where(sparkle[..., None], 1.0, c)
    return c, 0.5 + 0.3 * unit(n1)


def ice(s):
    n = pf(3, s, 5)
    c = mix((0.52, 0.68, 0.78), (0.74, 0.86, 0.92), unit(n * 1.3))
    f1, f2, _ = cells(6, s + 1)
    crack = sm(0.04, 0.0, f2 - f1)
    c = mix(c, (0.93, 0.97, 1.0), crack * 0.8)
    return c, 0.2 + 0.2 * unit(n) + 0.3 * crack


def snow_path(s):
    sc, _ = snow(s + 10)
    dc, _ = dirt(s + 11)
    rut = unit(pf(5, s, 4) + 0.5 * pf(12, s + 1, 3) + 0.25 * np.sin(2 * np.pi * _U * 3))
    c = mix(sc * 0.9, dc, sm(0.45, 0.75, rut) * 0.75)
    return c, 0.3 + 0.4 * (1 - rut)


def forest_floor(s):
    n1 = pf(4, s, 5)
    c = mix((0.18, 0.15, 0.09), (0.28, 0.24, 0.14), unit(n1 * 1.3))
    c = mix(c, (0.24, 0.32, 0.13), sm(0.2, 0.6, pf(6, s + 1, 3)) * 0.6)
    f1, _, cid = cells(34, s + 2)
    leaf = (f1 < 0.32) & (cid < 0.7)
    lc = np.where((cid < 0.25)[..., None], [0.46, 0.30, 0.12],
                  np.where((cid < 0.5)[..., None], [0.55, 0.42, 0.16], [0.33, 0.30, 0.13]))
    c = np.where(leaf[..., None], lc * (1.1 - f1)[..., None], c)
    needles = sm(0.9, 0.97, pr(40, s + 3, 2))
    c = c * (1 - 0.25 * needles)[..., None]
    return c, np.where(leaf, 0.7, 0.4 + 0.2 * unit(n1))


def lava_crack(s):
    base, h = cave_rock(s + 20)
    f1, f2, _ = cells(5, s)
    edge = f2 - f1
    glow = sm(0.06, 0.0, edge) * (0.6 + 0.4 * unit(pf(8, s + 1, 3)))
    hot = mix((0.55, 0.12, 0.03), (1.0, 0.55, 0.12), sm(0.3, 1.0, glow))
    c = mix(base * 0.8, hot, sm(0.1, 0.5, glow))
    return c, h * (1 - glow)


def farmland(s):
    t = np.sin(2 * np.pi * (_V * 14 + 0.05 * pf(2, s, 2)))
    c = mix((0.36, 0.26, 0.16), (0.50, 0.38, 0.24), unit(t))
    c *= grain(s + 1, 0.1)[..., None]
    sprout = (t > 0.55) & (pf(64, s + 2, 2) > 0.1)
    c = np.where(sprout[..., None], mix((0.30, 0.45, 0.15), (0.42, 0.55, 0.20), unit(pf(16, s + 3))), c)
    return c, 0.3 + 0.4 * unit(t)


MATERIALS = {
    "grass": (grass, 8.0), "meadow": (meadow, 8.0), "dry_grass": (dry_grass, 8.0), "dirt": (dirt, 6.0),
    "mud": (mud, 6.0), "cobble": (cobble, 5.0), "paving": (paving, 6.0), "rock": (rock, 12.0),
    "cave_rock": (cave_rock, 10.0), "red_rock": (red_rock, 14.0), "sand": (sand, 8.0), "red_sand": (red_sand, 8.0),
    "cracked_earth": (cracked_earth, 8.0), "badland_dirt": (badland_dirt, 8.0), "gravel": (gravel, 5.0),
    "snow": (snow, 10.0), "ice": (ice, 12.0), "snow_path": (snow_path, 6.0), "forest_floor": (forest_floor, 7.0),
    "lava_crack": (lava_crack, 8.0), "farmland": (farmland, 8.0),
}


def render(name):
    fn, _ = MATERIALS[name]
    seed = sum(ord(ch) * (i + 1) for i, ch in enumerate(name))
    c, h = fn(seed)
    rgba = np.empty((SIZE, SIZE, 4), dtype=np.uint8)
    rgba[..., :3] = np.round(np.clip(c, 0, 1) * 255)
    rgba[..., 3] = np.round(np.clip(h, 0, 1) * 255)
    return rgba


def scale(name):
    return MATERIALS[name][1]
