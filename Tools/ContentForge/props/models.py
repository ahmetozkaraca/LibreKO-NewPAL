"""Procedural scenery models.

Model frame: y up, metres, base on y = 0. Long structures run along local x; their front or
outside faces local +z. Collision shapes are listed in the same frame so the terrain builder can
emit matching collision triangles: ("box", cx, cy, cz, sx, sy, sz) is a closed box whose base is at
cy, ("floor", cx, cy, cz, sx, sz) is a walkable top quad at height cy.
"""
import numpy as np

from .mesh import T, S, Ry, Rx, Rz

PREFIX = "cf_"
MODELS = {}


class Model:
    def __init__(self, name, fn, radius, collision, ao):
        self.name = PREFIX + name
        self.fn = fn
        self.radius = radius
        self.collision = collision or []
        self.ao = ao


def model(name, radius, collision=None, ao=(0.0, 1.0)):
    def wrap(fn):
        MODELS[PREFIX + name] = Model(name, fn, radius, collision, ao)
        return fn
    return wrap


STONE = (0.56, 0.55, 0.52)
STONE_DARK = (0.40, 0.39, 0.37)
SAND_STONE = (0.78, 0.60, 0.42)
SAND_DARK = (0.60, 0.43, 0.29)
PLASTER = (0.88, 0.85, 0.76)
WHITE_STONE = (0.84, 0.84, 0.82)
WOOD = (0.45, 0.31, 0.19)
WOOD_DARK = (0.30, 0.20, 0.12)
WOOD_LIGHT = (0.62, 0.47, 0.30)
ROOF_RED = (0.60, 0.22, 0.16)
ROOF_BROWN = (0.42, 0.26, 0.18)
ROOF_BLUE = (0.25, 0.36, 0.55)
SNOW = (0.93, 0.95, 0.98)
KARUS_RED = (0.62, 0.10, 0.08)
ELMO_BLUE = (0.14, 0.30, 0.68)
GOLD = (0.85, 0.66, 0.22)
CANVAS = (0.80, 0.72, 0.56)
DOOR = (0.24, 0.15, 0.09)
WINDOW = (0.12, 0.12, 0.15)
MOSS = (0.36, 0.45, 0.22)
LEAF = [(0.27, 0.45, 0.17), (0.33, 0.52, 0.20), (0.22, 0.40, 0.16), (0.38, 0.55, 0.22)]
PINE = [(0.13, 0.30, 0.17), (0.16, 0.34, 0.19), (0.11, 0.27, 0.16)]
BARK = (0.36, 0.26, 0.18)
BIRCH_LEAF = [(0.52, 0.62, 0.24), (0.60, 0.66, 0.28), (0.46, 0.58, 0.22)]
OLIVE = [(0.46, 0.48, 0.22), (0.52, 0.50, 0.25), (0.40, 0.44, 0.20)]
ROCK_GREY = (0.50, 0.49, 0.47)
ROCK_RED = (0.66, 0.38, 0.25)
ROCK_DARK = (0.20, 0.19, 0.19)
ICE = (0.70, 0.86, 0.94)
LAVA = (1.0, 0.45, 0.10)
GLOW = (0.45, 0.90, 1.0)


def snow_top(base, threshold=0.45):
    def color(n, _c):
        return np.where(n[:, 1:2] > threshold, np.asarray(SNOW), np.asarray(base, float))
    return color


def snow_patchy(base):
    def color(n, c):
        hsh = np.sin(c[:, 0] * 12.9898 + c[:, 1] * 78.233 + c[:, 2] * 37.719) * 43758.5453
        pick = (hsh - np.floor(hsh)) < 0.6
        return np.where(((n[:, 1] > 0.28) & pick)[:, None], np.asarray(SNOW), np.asarray(base, float))
    return color


def moss_top(base, threshold=0.6):
    def color(n, _c):
        return np.where(n[:, 1:2] > threshold, np.asarray(MOSS), np.asarray(base, float))
    return color


def bands(base, dark, period):
    def color(_n, c):
        t = (np.sin(c[:, 1:2] * 2 * np.pi / period) + 1) / 2
        return np.asarray(base) * (1 - 0.35 * t) + np.asarray(dark) * 0.35 * t
    return color


# Trees and plants

def _broadleaf(m, height, crown, colors, lean=0.0):
    trunk_h = height * 0.5
    m.frustum(0.42 * height / 9, 0.22 * height / 9, trunk_h, 6, BARK, Rz(lean))
    for a in (0.4, 2.5, 4.4):
        m.frustum(0.14, 0.06, height * 0.28, 5, BARK,
                  T(0, trunk_h * 0.75, 0) @ Ry(a) @ Rz(0.85) @ Ry(0))
    rng = m.rng
    cy = trunk_h + crown * 0.55
    offsets = [(0, 0.35, 0)] + [(np.cos(a) * 0.55, rng.uniform(-0.15, 0.15), np.sin(a) * 0.55)
                                 for a in np.linspace(0, 2 * np.pi, 5)[:-1] + rng.uniform(0, 1.5)]
    for i, (ox, oy, oz) in enumerate(offsets):
        r = crown * rng.uniform(0.55, 0.75)
        m.blob((r, r * 0.8, r), colors[i % len(colors)],
               T(ox * crown + np.sin(lean) * -trunk_h, cy + oy * crown, oz * crown), subdiv=1, noise=0.2)


@model("tree_oak_a", 3.0, ao=(9.0, 0.55))
def tree_oak_a(m):
    _broadleaf(m, 9.0, 3.4, LEAF)


@model("tree_oak_b", 3.0, ao=(11.0, 0.55))
def tree_oak_b(m):
    _broadleaf(m, 11.0, 4.0, LEAF[1:] + LEAF[:1], lean=0.05)


@model("tree_oak_c", 2.5, ao=(7.0, 0.55))
def tree_oak_c(m):
    _broadleaf(m, 7.0, 2.8, [(0.40, 0.50, 0.18), (0.45, 0.52, 0.20), (0.36, 0.47, 0.17)])


def _pine(m, height, radius, colors, snowy=False):
    m.frustum(0.34 * height / 12, 0.08, height * 0.92, 6, BARK)
    tiers = 5
    for i in range(tiers):
        t = i / (tiers - 1)
        r = radius * (1.0 - 0.72 * t)
        y = height * (0.18 + 0.62 * t)
        h = height * 0.30 * (1.0 - 0.35 * t)
        col = colors[i % len(colors)]
        m.frustum(r, 0.0, h, 7, snow_patchy(col) if snowy else col, T(0, y, 0), phase=i * 0.7,
                  wobble=0.12, caps=True)


@model("tree_pine_a", 2.5, ao=(12.0, 0.5))
def tree_pine_a(m):
    _pine(m, 12.0, 3.0, PINE)


@model("tree_pine_b", 2.5, ao=(15.0, 0.5))
def tree_pine_b(m):
    _pine(m, 15.0, 3.4, PINE[1:] + PINE[:1])


@model("tree_snowpine_a", 2.5, ao=(12.0, 0.6))
def tree_snowpine_a(m):
    _pine(m, 12.0, 3.0, PINE, snowy=True)


@model("tree_snowpine_b", 2.5, ao=(15.0, 0.6))
def tree_snowpine_b(m):
    _pine(m, 15.0, 3.5, PINE[1:] + PINE[:1], snowy=True)


def _birch(m, height):
    rng = m.rng
    dark = rng.random(64) < 0.22

    def bark(_n, c):
        idx = (np.floor(c[:, 1] * 3.1).astype(int) * 7 + np.floor(np.arctan2(c[:, 2], c[:, 0]) * 2).astype(int)) % 64
        return np.where(dark[idx][:, None], np.asarray((0.15, 0.14, 0.13)), np.asarray((0.88, 0.87, 0.82)))
    for k in range(3):
        m.frustum(0.18, 0.13, height * 0.25, 6, bark, T(0, k * height * 0.25, 0), caps=False, jitter=0.02)
    m.frustum(0.13, 0.05, height * 0.2, 5, bark, T(0, height * 0.75, 0))
    for i in range(4):
        a = i * 1.7 + rng.uniform(0, 0.5)
        r = rng.uniform(1.2, 1.7)
        m.blob((r, r * 1.5, r), BIRCH_LEAF[i % 3],
               T(np.cos(a) * 0.9, height * rng.uniform(0.62, 0.86), np.sin(a) * 0.9), noise=0.22)


@model("tree_birch_a", 2.0, ao=(9.0, 0.6))
def tree_birch_a(m):
    _birch(m, 9.0)


@model("tree_birch_b", 2.0, ao=(11.0, 0.6))
def tree_birch_b(m):
    _birch(m, 11.0)


def _dead(m, height, color):
    rng = m.rng
    m.frustum(0.38, 0.12, height, 6, color, Rz(rng.uniform(-0.06, 0.06)))
    for i in range(5):
        y = height * rng.uniform(0.45, 0.85)
        a = i * 1.3 + rng.uniform(0, 0.6)
        tilt = rng.uniform(0.6, 1.1)
        ln = height * rng.uniform(0.25, 0.4)
        m.frustum(0.12, 0.03, ln, 4, color, T(0, y, 0) @ Ry(a) @ Rz(tilt))
        m.frustum(0.05, 0.015, ln * 0.5, 4, color,
                  T(0, y, 0) @ Ry(a) @ Rz(tilt) @ T(0, ln * 0.6, 0) @ Rz(-0.7))


@model("tree_dead_a", 2.0, ao=(7.0, 0.7))
def tree_dead_a(m):
    _dead(m, 7.0, (0.38, 0.33, 0.28))


@model("tree_dead_b", 2.0, ao=(9.0, 0.7))
def tree_dead_b(m):
    _dead(m, 9.0, (0.30, 0.28, 0.26))


def _acacia(m, colors):
    rng = m.rng
    m.frustum(0.35, 0.22, 3.6, 6, (0.40, 0.30, 0.22), Rz(0.12))
    for a in (0.3, 2.4, 4.3):
        m.frustum(0.2, 0.1, 3.0, 5, (0.40, 0.30, 0.22), T(-0.4, 3.3, 0) @ Ry(a) @ Rz(0.7))
    for i in range(4):
        a = i * 1.57 + rng.uniform(0, 0.6)
        m.blob((2.6, 0.7, 2.6), colors[i % len(colors)],
               T(-0.4 + np.cos(a) * 1.6, 5.6 + rng.uniform(-0.2, 0.3), np.sin(a) * 1.6), noise=0.15)


@model("tree_acacia_a", 3.5, ao=(6.5, 0.6))
def tree_acacia_a(m):
    _acacia(m, OLIVE)


@model("tree_acacia_b", 3.5, ao=(6.5, 0.6))
def tree_acacia_b(m):
    _acacia(m, [(0.50, 0.46, 0.22), (0.56, 0.50, 0.26)])


def _bush(m, colors, snowy=False, count=3, size=1.0):
    rng = m.rng
    for i in range(count):
        a = i * 2.1 + rng.uniform(0, 0.8)
        r = size * rng.uniform(0.75, 1.1)
        col = colors[i % len(colors)]
        m.blob((r, r * 0.75, r), snow_top(col, 0.5) if snowy else col,
               T(np.cos(a) * 0.6 * size, r * 0.55, np.sin(a) * 0.6 * size), noise=0.25, flat_bottom=-r * 0.4)


@model("bush_a", 1.3, ao=(1.6, 0.6))
def bush_a(m):
    _bush(m, LEAF)


@model("bush_b", 1.6, ao=(2.0, 0.6))
def bush_b(m):
    _bush(m, PINE + LEAF[:1], count=4, size=1.25)


@model("bush_dry_a", 1.2, ao=(1.4, 0.7))
def bush_dry_a(m):
    _bush(m, [(0.52, 0.47, 0.26), (0.46, 0.40, 0.22), (0.58, 0.50, 0.30)], size=0.85)


@model("bush_snow_a", 1.3, ao=(1.6, 0.7))
def bush_snow_a(m):
    _bush(m, PINE, snowy=True)


# Rocks

def _rock(m, radii, color, noise=0.25, subdiv=1):
    m.blob(radii, color, T(0, radii[1] * 0.45, 0), subdiv=subdiv, noise=noise, jitter=0.08)


@model("rock_a", 1.0, ao=(1.0, 0.75))
def rock_a(m):
    _rock(m, (1.0, 0.6, 0.8), ROCK_GREY)


@model("rock_b", 1.2, ao=(1.2, 0.75))
def rock_b(m):
    _rock(m, (1.3, 0.8, 1.0), moss_top(ROCK_GREY, 0.7))


@model("boulder_a", 2.6, [("box", 0, 0, 0, 3.4, 2.6, 2.8)], ao=(3.0, 0.7))
def boulder_a(m):
    _rock(m, (2.4, 1.8, 2.0), ROCK_GREY, subdiv=2)


@model("boulder_b", 3.2, [("box", 0, 0, 0, 4.4, 3.4, 3.4)], ao=(4.0, 0.7))
def boulder_b(m):
    _rock(m, (3.1, 2.4, 2.5), moss_top(ROCK_GREY, 0.65), subdiv=2)


@model("rock_red_a", 1.2, ao=(1.2, 0.75))
def rock_red_a(m):
    _rock(m, (1.3, 0.7, 1.0), ROCK_RED)


@model("boulder_red_a", 3.0, [("box", 0, 0, 0, 4.0, 3.0, 3.2)], ao=(3.5, 0.7))
def boulder_red_a(m):
    _rock(m, (2.8, 2.1, 2.3), bands(ROCK_RED, (0.45, 0.24, 0.15), 0.9), subdiv=2)


@model("rock_dark_a", 1.2, ao=(1.2, 0.8))
def rock_dark_a(m):
    _rock(m, (1.2, 0.8, 1.0), ROCK_DARK, noise=0.35)


@model("boulder_dark_a", 3.0, [("box", 0, 0, 0, 4.0, 3.0, 3.2)], ao=(3.5, 0.75))
def boulder_dark_a(m):
    _rock(m, (2.8, 2.2, 2.3), ROCK_DARK, noise=0.35, subdiv=2)


@model("rock_snow_a", 1.2, ao=(1.2, 0.8))
def rock_snow_a(m):
    _rock(m, (1.3, 0.8, 1.0), snow_top(ROCK_GREY, 0.5))


@model("boulder_snow_a", 3.0, [("box", 0, 0, 0, 4.0, 3.0, 3.2)], ao=(3.5, 0.75))
def boulder_snow_a(m):
    _rock(m, (2.8, 2.1, 2.3), snow_top(ROCK_GREY, 0.45), subdiv=2)


def _cliff(m, color):
    rng = m.rng
    x = z = 0.0
    for k in range(3):
        r0 = 5.0 * (1.0 - 0.22 * k)
        x += rng.uniform(-0.6, 0.6)
        z += rng.uniform(-0.6, 0.6)
        m.frustum(r0, r0 * 0.78, 5.6, 7, color, T(x, k * 4.8 - 1.0, z), phase=rng.uniform(0, 1), wobble=0.28)
    for a in (0.6, 2.9):
        m.frustum(2.6, 1.6, 7.0, 5, color, T(np.cos(a) * 4.2, -0.5, np.sin(a) * 3.0) @ Rz(0.12 * np.cos(a)),
                  phase=a, wobble=0.25)


@model("cliff_a", 6.0, [("box", 0, 0, 0, 8.0, 14.0, 8.0)], ao=(12.0, 0.65))
def cliff_a(m):
    _cliff(m, bands(ROCK_GREY, (0.36, 0.35, 0.34), 1.6))


@model("cliff_red_a", 6.0, [("box", 0, 0, 0, 8.0, 14.0, 8.0)], ao=(12.0, 0.7))
def cliff_red_a(m):
    _cliff(m, bands(ROCK_RED, (0.46, 0.24, 0.15), 1.4))


@model("cliff_dark_a", 6.0, [("box", 0, 0, 0, 8.0, 14.0, 8.0)], ao=(12.0, 0.7))
def cliff_dark_a(m):
    _cliff(m, bands(ROCK_DARK, (0.12, 0.11, 0.11), 1.8))


@model("cliff_snow_a", 6.0, [("box", 0, 0, 0, 8.0, 14.0, 8.0)], ao=(12.0, 0.75))
def cliff_snow_a(m):
    _cliff(m, snow_top(ROCK_GREY, 0.4))


@model("ice_spike_a", 2.0, ao=(5.0, 0.8))
def ice_spike_a(m):
    rng = m.rng
    for i in range(5):
        a = i * 1.26 + rng.uniform(0, 0.5)
        h = rng.uniform(2.5, 6.5)
        m.frustum(rng.uniform(0.5, 1.0), 0.0, h, 5, ICE,
                  T(np.cos(a) * 0.8, -0.3, np.sin(a) * 0.8) @ Ry(a) @ Rz(rng.uniform(-0.35, 0.35)), jitter=0.08)


@model("stalagmite_a", 1.5, ao=(4.0, 0.7))
def stalagmite_a(m):
    rng = m.rng
    for i in range(3):
        a = i * 2.1
        m.frustum(rng.uniform(0.6, 1.1), 0.05, rng.uniform(2.5, 5.5), 6, (0.30, 0.27, 0.25),
                  T(np.cos(a) * 0.7, -0.2, np.sin(a) * 0.7), wobble=0.2)


@model("lava_rock_a", 2.0, ao=(2.0, 0.8))
def lava_rock_a(m):
    rng = m.rng
    m.blob((2.0, 1.1, 1.7), ROCK_DARK, T(0, 0.5, 0), subdiv=1, noise=0.4)
    for i in range(5):
        a = rng.uniform(0, 2 * np.pi)
        m.blob((0.45, 0.3, 0.45), LAVA, T(np.cos(a) * 1.3, 0.75, np.sin(a) * 1.1), subdiv=0, noise=0.2,
               part="glow", jitter=0.0)


# Buildings

STYLES = {
    "neutral": {"wall": PLASTER, "base": STONE, "roof": ROOF_BROWN, "wood": WOOD, "trim": WOOD_DARK},
    "elmorad": {"wall": WHITE_STONE, "base": (0.70, 0.70, 0.68), "roof": ROOF_BLUE, "wood": WOOD_LIGHT,
                "trim": (0.30, 0.34, 0.45)},
    "snow": {"wall": (0.52, 0.40, 0.28), "base": STONE_DARK, "roof": SNOW, "wood": WOOD_DARK, "trim": WOOD_DARK},
}


def _windows(m, width, y, z, count, xf=np.eye(4)):
    for i in range(count):
        x = (i - (count - 1) / 2) * width / count
        m.box((0.8, 0.9, 0.08), WINDOW, xf @ T(x, y, z), jitter=0.0)


def _cottage(m, st):
    m.box((8.0, 0.6, 6.0), st["base"])
    m.box((7.8, 2.8, 5.8), st["wall"], T(0, 0.6, 0))
    for x in (-3.85, 3.85):
        m.box((0.25, 3.4, 0.25), st["trim"], T(x, 0, 2.85), jitter=0.02)
        m.box((0.25, 3.4, 0.25), st["trim"], T(x, 0, -2.85), jitter=0.02)
    m.gable(9.0, 7.0, 3.0, st["roof"], st["wall"], T(0, 3.4, 0))
    m.box((1.2, 2.0, 0.1), DOOR, T(0, 0.3, 2.92))
    _windows(m, 6.0, 1.6, 2.92, 2, T(0, 0, 0) @ S(1))
    m.box((0.8, 0.9, 0.08), WINDOW, T(0, 1.6, -2.92))
    m.box((0.9, 3.0, 0.9), st["base"], T(2.4, 3.6, -1.2))


def _two_storey(m, st):
    m.box((9.0, 3.4, 7.0), st["base"])
    m.box((9.6, 3.0, 7.6), st["wall"], T(0, 3.4, 0))
    for x in np.linspace(-4.7, 4.7, 5):
        m.box((0.22, 3.0, 0.1), st["trim"], T(x, 3.4, 3.82), jitter=0.02)
        m.box((0.22, 3.0, 0.1), st["trim"], T(x, 3.4, -3.82), jitter=0.02)
    m.box((9.7, 0.25, 7.7), st["trim"], T(0, 3.3, 0))
    m.gable(10.6, 8.6, 3.8, st["roof"], st["wall"], T(0, 6.4, 0))
    m.box((1.4, 2.4, 0.1), DOOR, T(0, 0, 3.52))
    _windows(m, 7.0, 1.4, 3.52, 2)
    _windows(m, 8.0, 4.6, 3.84, 3)
    _windows(m, 8.0, 4.6, -3.84, 3)


def _long_house(m, st):
    m.box((14.0, 0.5, 7.0), st["base"])
    for i, x in enumerate(np.linspace(-6.5, 6.5, 14)):
        m.box((1.0, 3.2, 6.8), st["wood"] if i % 2 else st["wall"], T(x, 0.5, 0), jitter=0.06)
    m.gable(15.0, 8.2, 3.4, st["roof"], st["wood"], T(0, 3.7, 0))
    m.box((2.2, 2.6, 0.1), DOOR, T(-3.0, 0.5, 3.45))
    m.box((2.2, 2.6, 0.1), DOOR, T(3.5, 0.5, 3.45))


HOUSE_BOX = {"a": (8.0, 4.0, 6.0), "b": (9.6, 7.0, 7.6), "c": (14.0, 4.5, 7.0)}


def _register_houses():
    for style, st in STYLES.items():
        for kind, fn in (("a", _cottage), ("b", _two_storey), ("c", _long_house)):
            sx, sy, sz = HOUSE_BOX[kind]
            model(f"house_{style}_{kind}", max(sx, sz) / 2 + 0.5, [("box", 0, 0, 0, sx, sy, sz)],
                  ao=(4.0, 0.7))(lambda m, st=st, fn=fn: fn(m, st))


_register_houses()


def _flat_house(m, h, w, d, wall, trim, awning):
    m.box((w, h, d), wall)
    m.box((w + 0.3, 0.3, d + 0.3), trim, T(0, h, 0))
    for sx, sz, x, z in ((w, 0.35, 0, d / 2 - 0.17), (w, 0.35, 0, -d / 2 + 0.17),
                         (0.35, d, w / 2 - 0.17, 0), (0.35, d, -w / 2 + 0.17, 0)):
        m.box((sx, 0.7, sz), wall, T(x, h + 0.3, z))
    m.box((1.4, 2.3, 0.1), DOOR, T(0, 0, d / 2 + 0.03))
    m.box((2.6, 0.08, 1.4), awning, T(0, 2.6, d / 2 + 0.7) @ Rx(0.25), jitter=0.02)
    for x in (-w / 3, w / 3):
        m.box((0.7, 0.8, 0.08), WINDOW, T(x, h * 0.55, d / 2 + 0.03), jitter=0.0)


@model("house_karus_a", 4.5, [("box", 0, 0, 0, 8.0, 4.4, 7.0)], ao=(4.0, 0.7))
def house_karus_a(m):
    _flat_house(m, 4.0, 8.0, 7.0, SAND_STONE, SAND_DARK, KARUS_RED)


@model("house_karus_b", 5.5, [("box", 0, 0, 0, 10.0, 7.6, 8.0)], ao=(6.0, 0.7))
def house_karus_b(m):
    _flat_house(m, 4.0, 10.0, 8.0, SAND_STONE, SAND_DARK, KARUS_RED)
    m.box((6.0, 3.2, 5.0), (0.74, 0.56, 0.40), T(-1.5, 4.3, -1.2))
    m.box((6.3, 0.3, 5.3), SAND_DARK, T(-1.5, 7.5, -1.2))
    m.box((0.7, 0.8, 0.08), WINDOW, T(-1.5, 5.6, 1.33), jitter=0.0)


@model("house_karus_c", 7.5, [("box", 0, 0, 0, 13.0, 5.0, 8.0)], ao=(5.0, 0.7))
def house_karus_c(m):
    _flat_house(m, 4.6, 13.0, 8.0, (0.74, 0.55, 0.38), SAND_DARK, KARUS_RED)
    m.blob((2.4, 2.0, 2.4), (0.70, 0.36, 0.22), T(2.5, 4.9, -0.5), subdiv=2, noise=0.0, flat_bottom=0.0)


def _wall_piece(m, wall, dark, length=10.0, height=7.0, thick=2.4):
    m.box((length, height, thick), wall, jitter=0.03)
    m.box((length, 0.5, thick + 0.4), dark, T(0, 0, 0))
    n = int(length / 2.0)
    for i in range(n):
        x = (i + 0.5) * length / n - length / 2
        m.box((1.1, 1.3, 0.6), wall, T(x, height, thick / 2 - 0.3), jitter=0.05)
        m.box((1.1, 0.7, 0.4), wall, T(x, height, -thick / 2 + 0.2), jitter=0.05)


@model("wall_stone", 5.0, [("box", 0, 0, 0, 10.0, 8.0, 2.4)], ao=(7.0, 0.7))
def wall_stone(m):
    _wall_piece(m, STONE, STONE_DARK)


@model("wall_sand", 5.0, [("box", 0, 0, 0, 10.0, 8.0, 2.4)], ao=(7.0, 0.7))
def wall_sand(m):
    _wall_piece(m, SAND_STONE, SAND_DARK)


@model("wall_white", 5.0, [("box", 0, 0, 0, 10.0, 8.0, 2.4)], ao=(7.0, 0.7))
def wall_white(m):
    _wall_piece(m, WHITE_STONE, (0.62, 0.62, 0.60))


def _tower(m, wall, roof):
    m.frustum(3.6, 3.3, 11.0, 8, wall, phase=np.pi / 8)
    m.frustum(3.9, 3.9, 0.6, 8, wall, T(0, 11.0, 0), phase=np.pi / 8)
    for i in range(8):
        a = i * np.pi / 4
        m.box((1.2, 1.2, 0.6), wall, T(np.cos(a) * 3.6, 11.6, np.sin(a) * 3.6) @ Ry(-a + np.pi / 2))
    if roof is not None:
        m.frustum(4.2, 0.0, 5.0, 8, roof, T(0, 12.3, 0), phase=np.pi / 8)
    for a in (0.0, np.pi / 2, np.pi, 1.5 * np.pi):
        m.box((0.5, 1.2, 0.1), WINDOW, T(np.cos(a) * 3.45, 7.0, np.sin(a) * 3.45) @ Ry(-a + np.pi / 2),
              jitter=0.0)


TOWER_COLL = [("box", 0, 0, 0, 6.6, 12.0, 6.6)]


@model("tower_stone", 4.0, TOWER_COLL, ao=(10.0, 0.7))
def tower_stone(m):
    _tower(m, STONE, ROOF_RED)


@model("tower_sand", 4.0, TOWER_COLL, ao=(10.0, 0.7))
def tower_sand(m):
    _tower(m, SAND_STONE, None)


@model("tower_white", 4.0, TOWER_COLL, ao=(10.0, 0.7))
def tower_white(m):
    _tower(m, WHITE_STONE, ROOF_BLUE)


def _gatehouse(m, wall, dark, banner):
    for x in (-6.5, 6.5):
        m.box((5.0, 12.0, 6.0), wall, T(x, 0, 0))
        m.box((5.4, 0.5, 6.4), dark, T(x, 12.0, 0))
        for cx in (-1.8, 0.0, 1.8):
            m.box((1.0, 1.2, 1.0), wall, T(x + cx, 12.5, 2.7))
            m.box((1.0, 1.2, 1.0), wall, T(x + cx, 12.5, -2.7))
        m.box((1.4, 3.2, 0.08), banner, T(x, 7.0, 3.05), jitter=0.02)
    m.box((8.0, 4.0, 5.0), wall, T(0, 7.5, 0))
    m.box((8.0, 0.4, 5.4), dark, T(0, 11.5, 0))
    m.box((8.0, 0.6, 0.3), WOOD_DARK, T(0, 7.0, 2.3))


GATE_COLL = [("box", -6.5, 0, 0, 5.0, 12.0, 6.0), ("box", 6.5, 0, 0, 5.0, 12.0, 6.0)]


@model("gatehouse_stone", 9.0, GATE_COLL, ao=(10.0, 0.7))
def gatehouse_stone(m):
    _gatehouse(m, STONE, STONE_DARK, (0.45, 0.35, 0.20))


@model("gatehouse_sand", 9.0, GATE_COLL, ao=(10.0, 0.7))
def gatehouse_sand(m):
    _gatehouse(m, SAND_STONE, SAND_DARK, KARUS_RED)


@model("gatehouse_white", 9.0, GATE_COLL, ao=(10.0, 0.7))
def gatehouse_white(m):
    _gatehouse(m, WHITE_STONE, (0.62, 0.62, 0.60), ELMO_BLUE)


def _keep(m, wall, dark, roof, banner):
    m.box((26.0, 1.0, 26.0), dark)
    m.box((24.0, 16.0, 24.0), wall, T(0, 1.0, 0))
    m.box((25.0, 0.6, 25.0), dark, T(0, 17.0, 0))
    for i in range(12):
        t = (i + 0.5) / 12 * 24 - 12
        for x, z in ((t, 12.2), (t, -12.2), (12.2, t), (-12.2, t)):
            m.box((1.2, 1.4, 1.2), wall, T(x, 17.6, z))
    for x in (-12.0, 12.0):
        for z in (-12.0, 12.0):
            m.frustum(4.2, 3.8, 22.0, 8, wall, T(x, 0, z), phase=np.pi / 8)
            if roof is not None:
                m.frustum(4.8, 0.0, 6.0, 8, roof, T(x, 22.0, z), phase=np.pi / 8)
            else:
                m.frustum(4.5, 4.5, 1.0, 8, dark, T(x, 22.0, z), phase=np.pi / 8)
    m.box((10.0, 10.0, 10.0), wall, T(0, 17.6, 0))
    if roof is not None:
        m.frustum(8.0, 0.0, 7.0, 4, roof, T(0, 27.6, 0), phase=np.pi / 4)
    else:
        m.box((11.0, 1.0, 11.0), dark, T(0, 27.6, 0))
    m.box((4.0, 6.0, 0.2), DOOR, T(0, 1.0, 12.05))
    for x in (-6.0, 6.0):
        m.box((2.0, 6.0, 0.1), banner, T(x, 8.0, 12.08), jitter=0.02)
    for x in np.linspace(-8, 8, 4):
        for y in (6.0, 12.0):
            m.box((1.0, 1.8, 0.1), WINDOW, T(x, y, -12.05), jitter=0.0)


KEEP_COLL = [("box", 0, 0, 0, 26.0, 18.0, 26.0)] + [("box", x, 0, z, 8.0, 22.0, 8.0)
                                                    for x in (-12.0, 12.0) for z in (-12.0, 12.0)]


@model("keep_stone", 17.0, KEEP_COLL, ao=(20.0, 0.7))
def keep_stone(m):
    _keep(m, STONE, STONE_DARK, ROOF_RED, (0.55, 0.45, 0.22))


@model("keep_sand", 17.0, KEEP_COLL, ao=(20.0, 0.7))
def keep_sand(m):
    _keep(m, SAND_STONE, SAND_DARK, None, KARUS_RED)


@model("keep_white", 17.0, KEEP_COLL, ao=(20.0, 0.7))
def keep_white(m):
    _keep(m, WHITE_STONE, (0.62, 0.62, 0.60), ROOF_BLUE, ELMO_BLUE)


def _stall(m, stripes):
    for x in (-1.6, 1.6):
        for z in (-0.9, 0.9):
            m.frustum(0.08, 0.08, 2.6 if z < 0 else 2.2, 4, WOOD, T(x, 0, z))
    m.box((3.4, 1.0, 1.2), WOOD_LIGHT, T(0, 0, 0.5))
    for i in range(6):
        m.box((0.6, 0.06, 2.4), stripes[i % 2], T(-1.5 + i * 0.6, 2.4, 0) @ Rx(0.18), jitter=0.02)
    rng = m.rng
    goods = [(0.80, 0.20, 0.15), (0.85, 0.65, 0.20), (0.35, 0.55, 0.20), (0.55, 0.35, 0.60)]
    for i in range(5):
        m.box((0.5, 0.35, 0.5), goods[rng.integers(4)], T(-1.3 + i * 0.65, 1.0, 0.6), jitter=0.1)
    m.box((0.8, 0.8, 0.8), WOOD, T(2.1, 0, -0.4))


@model("stall_a", 2.0, ao=(2.6, 0.75))
def stall_a(m):
    _stall(m, [(0.80, 0.15, 0.12), (0.92, 0.88, 0.80)])


@model("stall_b", 2.0, ao=(2.6, 0.75))
def stall_b(m):
    _stall(m, [(0.18, 0.35, 0.70), (0.92, 0.88, 0.80)])


@model("stall_c", 2.0, ao=(2.6, 0.75))
def stall_c(m):
    _stall(m, [(0.30, 0.55, 0.25), (0.90, 0.80, 0.40)])


def _tent(m, color):
    m.gable(4.6, 3.8, 2.7, color, tuple(c * 0.8 for c in color))
    m.frustum(0.06, 0.06, 3.1, 4, WOOD, T(2.3, 0, 0))
    m.frustum(0.06, 0.06, 3.1, 4, WOOD, T(-2.3, 0, 0))


def _yurt(m, color):
    m.frustum(2.8, 2.7, 1.8, 10, color)
    m.frustum(2.9, 0.4, 1.8, 10, tuple(c * 0.85 for c in color), T(0, 1.8, 0))
    m.frustum(0.08, 0.08, 1.2, 4, WOOD, T(0, 3.4, 0))
    m.box((1.1, 1.6, 0.1), DOOR, T(0, 0, 2.72))


TENT_COLORS = {"karus": (0.62, 0.20, 0.14), "elmorad": (0.22, 0.36, 0.66), "neutral": CANVAS}
for _n, _c in TENT_COLORS.items():
    model(f"tent_{_n}", 2.5, [("box", 0, 0, 0, 4.4, 2.6, 3.4)], ao=(2.5, 0.75))(lambda m, c=_c: _tent(m, c))
    model(f"yurt_{_n}", 3.0, [("box", 0, 0, 0, 4.8, 3.0, 4.8)], ao=(3.0, 0.75))(lambda m, c=_c: _yurt(m, c))


@model("palisade", 4.0, [("box", 0, 0, 0, 8.0, 4.0, 0.9)], ao=(3.8, 0.7))
def palisade(m):
    rng = m.rng
    for i in range(13):
        x = -3.9 + i * 0.65
        h = rng.uniform(3.4, 4.0)
        m.frustum(0.33, 0.30, h, 6, WOOD, T(x, 0, 0), jitter=0.08)
        m.frustum(0.30, 0.0, 0.7, 6, WOOD_LIGHT, T(x, h, 0))
    m.box((8.0, 0.25, 0.2), WOOD_DARK, T(0, 2.4, -0.35))


@model("watchtower", 3.0, [("box", 0, 0, 0, 4.2, 8.0, 4.2)], ao=(9.0, 0.7))
def watchtower(m):
    for x in (-1.8, 1.8):
        for z in (-1.8, 1.8):
            m.frustum(0.2, 0.18, 7.2, 5, WOOD, T(x, 0, z))
    m.box((4.4, 0.3, 4.4), WOOD_LIGHT, T(0, 5.6, 0))
    for sx, sz, x, z in ((4.4, 0.15, 0, 2.1), (4.4, 0.15, 0, -2.1), (0.15, 4.4, 2.1, 0), (0.15, 4.4, -2.1, 0)):
        m.box((sx, 1.0, sz), WOOD, T(x, 5.9, z))
    m.frustum(3.6, 0.0, 2.2, 4, ROOF_BROWN, T(0, 7.2, 0), phase=np.pi / 4)
    m.box((0.12, 5.6, 0.12), WOOD_DARK, T(0, 0, 1.8) @ Rx(0.9) @ T(0, -1.0, 0))


def _banner(m, color):
    m.frustum(0.09, 0.07, 6.5, 5, WOOD_DARK)
    m.frustum(0.2, 0.0, 0.4, 5, GOLD, T(0, 6.5, 0))
    m.box((1.5, 0.1, 0.1), WOOD_DARK, T(0, 6.0, 0))
    m.panel(1.3, 2.6, color, T(0, 3.3, 0.07))
    m.panel(0.5, 0.6, GOLD, T(0, 4.6, 0.09))


for _n, _c in (("karus", KARUS_RED), ("elmorad", ELMO_BLUE), ("neutral", (0.45, 0.35, 0.20))):
    model(f"banner_{_n}", 0.5, ao=(6.0, 0.8))(lambda m, c=_c: _banner(m, c))


# Ruins and monuments

RUIN = (0.66, 0.63, 0.56)


@model("column", 1.0, [("box", 0, 0, 0, 1.6, 6.5, 1.6)], ao=(6.0, 0.7))
def column(m):
    m.box((1.7, 0.5, 1.7), RUIN)
    m.frustum(0.56, 0.5, 5.6, 12, moss_top(RUIN), T(0, 0.5, 0))
    m.box((1.6, 0.45, 1.6), RUIN, T(0, 6.1, 0))


@model("column_broken", 1.0, [("box", 0, 0, 0, 1.6, 2.8, 1.6)], ao=(3.0, 0.7))
def column_broken(m):
    m.box((1.7, 0.5, 1.7), moss_top(RUIN))
    m.frustum(0.56, 0.54, 2.0, 12, RUIN, T(0, 0.5, 0))
    m.blob((0.55, 0.35, 0.55), RUIN, T(0, 2.5, 0), subdiv=1, noise=0.5)


@model("column_fallen", 3.0, ao=(1.2, 0.8))
def column_fallen(m):
    m.frustum(0.55, 0.53, 2.8, 12, moss_top(RUIN, 0.8), T(-3.0, 0.5, 0) @ Rz(-np.pi / 2) @ T(0, 0, 0))
    m.frustum(0.53, 0.5, 2.2, 12, RUIN, T(0.6, 0.48, 0.3) @ Ry(0.25) @ Rz(-np.pi / 2))
    m.box((1.6, 0.45, 1.6), RUIN, T(3.6, 0, -0.5) @ Ry(0.6) @ Rz(0.2))


def _ruin_wall(m, count, max_h):
    rng = m.rng
    for i in range(count):
        h = rng.uniform(0.8, max_h)
        m.box((2.0, h, 1.2), moss_top(RUIN, 0.7), T(-count + 1 + i * 2.0, 0, rng.uniform(-0.1, 0.1)), jitter=0.07)
        if rng.random() < 0.5:
            m.box((0.9, 0.5, 0.9), RUIN, T(-count + 1 + i * 2.0 + rng.uniform(-1.5, 1.5), 0,
                                           rng.uniform(1.0, 2.2)) @ Ry(rng.uniform(0, 3)))


@model("ruin_wall_a", 5.0, [("box", 0, 0, 0, 10.0, 2.5, 1.2)], ao=(3.0, 0.7))
def ruin_wall_a(m):
    _ruin_wall(m, 5, 3.5)


@model("ruin_wall_b", 4.0, [("box", 0, 0, 0, 8.0, 3.5, 1.2)], ao=(4.0, 0.7))
def ruin_wall_b(m):
    _ruin_wall(m, 4, 4.5)


@model("ruin_arch", 3.5, [("box", -2.6, 0, 0, 1.4, 6.0, 1.4), ("box", 2.6, 0, 0, 1.4, 6.0, 1.4)],
       ao=(6.0, 0.7))
def ruin_arch(m):
    for x in (-2.6, 2.6):
        m.box((1.4, 5.4, 1.4), moss_top(RUIN), T(x, 0, 0))
    m.box((7.0, 1.1, 1.6), moss_top(RUIN), T(0, 5.4, 0))
    m.box((1.5, 0.6, 1.5), RUIN, T(-2.6, 6.5, 0))


@model("monolith", 1.2, [("box", 0, 0, 0, 1.8, 5.0, 1.0)], ao=(5.0, 0.7))
def monolith(m):
    m.frustum(1.0, 0.75, 5.2, 4, moss_top((0.52, 0.51, 0.50)), S(1.0, 1.0, 0.5) @ T(0, -0.2, 0),
              phase=np.pi / 4, wobble=0.12)


@model("monument", 5.0, [("box", 0, 0, 0, 8.0, 2.0, 8.0), ("box", 0, 0, 0, 3.0, 15.0, 3.0)], ao=(14.0, 0.75))
def monument(m):
    m.box((8.0, 1.0, 8.0), STONE_DARK)
    m.box((6.0, 1.0, 6.0), STONE, T(0, 1.0, 0))
    m.frustum(1.5, 0.95, 12.0, 4, WHITE_STONE, T(0, 2.0, 0), phase=np.pi / 4)
    m.frustum(0.95, 0.0, 1.6, 4, GOLD, T(0, 14.0, 0), phase=np.pi / 4)
    m.box((2.6, 0.8, 2.6), GOLD, T(0, 2.0, 0))


@model("gravestone", 0.6, ao=(1.2, 0.75))
def gravestone(m):
    m.box((0.8, 1.0, 0.22), (0.55, 0.55, 0.53), Rz(m.rng.uniform(-0.1, 0.1)))
    m.blob((0.4, 0.2, 0.11), (0.55, 0.55, 0.53), T(0, 1.0, 0), subdiv=1, noise=0.05)


# Town and camp furniture

@model("warp_stone", 3.8, ao=(5.0, 0.8))
def warp_stone(m):
    m.frustum(3.8, 3.8, 0.45, 8, STONE_DARK, phase=np.pi / 8)
    m.frustum(3.1, 3.1, 0.25, 8, STONE, T(0, 0.45, 0), phase=np.pi / 8)
    m.frustum(1.3, 1.3, 0.06, 8, GLOW, T(0, 0.7, 0), phase=np.pi / 8, part="glow", jitter=0.0)
    for i in range(4):
        a = i * np.pi / 2 + np.pi / 4
        x, z = np.cos(a) * 3.1, np.sin(a) * 3.1
        m.frustum(0.35, 0.22, 2.6, 4, (0.25, 0.26, 0.32), T(x, 0.45, z), phase=np.pi / 4)
        m.blob((0.22, 0.3, 0.22), GLOW, T(x, 3.35, z), subdiv=0, noise=0.0, part="glow", jitter=0.0)
    m.blob((0.55, 0.85, 0.55), GLOW, T(0, 6.2, 0), subdiv=0, noise=0.0, part="glow", jitter=0.0)


@model("portal", 4.5, [("box", -3.4, 0, 0, 1.6, 8.0, 1.6), ("box", 3.4, 0, 0, 1.6, 8.0, 1.6)], ao=(8.0, 0.75))
def portal(m):
    m.frustum(4.8, 4.8, 0.4, 8, STONE_DARK, phase=np.pi / 8)
    for x in (-3.4, 3.4):
        m.box((1.6, 7.6, 1.6), (0.30, 0.31, 0.38), T(x, 0.4, 0))
        m.frustum(0.5, 0.0, 1.0, 4, GLOW, T(x, 8.0, 0), phase=np.pi / 4, part="glow", jitter=0.0)
    m.box((8.4, 1.2, 1.8), (0.30, 0.31, 0.38), T(0, 8.0, 0))
    m.panel(5.2, 7.4, GLOW, T(0, 0.5, 0), part="glow")


def _bridge(m, deck, rail, piers):
    m.box((10.0, 0.8, 7.0), deck, T(0, -0.8, 0), top=tuple(c * 0.9 for c in deck))
    for z in (-3.35, 3.35):
        m.box((10.0, 0.25, 0.3), rail, T(0, 0.9, z))
        for x in np.linspace(-5.0, 5.0, 5):
            m.box((0.35, 1.15, 0.35), rail, T(x, 0, z))
    if piers:
        for x in (-2.5, 2.5):
            m.box((1.6, 9.2, 6.4), rail, T(x, -10.0, 0))


BRIDGE_COLL = [("floor", 0, 0.0, 0, 10.0, 7.0), ("box", 0, 0, -3.35, 10.0, 1.2, 0.35),
               ("box", 0, 0, 3.35, 10.0, 1.2, 0.35)]


@model("bridge_stone", 5.0, BRIDGE_COLL, ao=(1.0, 0.8))
def bridge_stone(m):
    _bridge(m, (0.52, 0.50, 0.46), STONE, True)


@model("bridge_wood", 5.0, BRIDGE_COLL, ao=(1.0, 0.8))
def bridge_wood(m):
    _bridge(m, WOOD_LIGHT, WOOD, True)


@model("fountain", 3.5, [("box", 0, 0, 0, 5.6, 1.0, 5.6)], ao=(3.0, 0.8))
def fountain(m):
    m.frustum(3.3, 3.3, 0.8, 8, STONE, phase=np.pi / 8)
    m.frustum(2.9, 2.9, 0.1, 8, (0.28, 0.45, 0.58), T(0, 0.7, 0), phase=np.pi / 8, jitter=0.0)
    m.frustum(0.45, 0.4, 2.2, 8, WHITE_STONE)
    m.frustum(1.0, 1.4, 0.4, 8, WHITE_STONE, T(0, 2.2, 0))
    m.blob((0.35, 0.5, 0.35), GOLD, T(0, 2.9, 0), subdiv=1, noise=0.0)


@model("well", 1.6, [("box", 0, 0, 0, 2.4, 1.0, 2.4)], ao=(2.5, 0.75))
def well(m):
    m.frustum(1.2, 1.2, 0.9, 8, STONE)
    m.frustum(0.95, 0.95, 0.05, 8, (0.10, 0.14, 0.18), T(0, 0.86, 0), jitter=0.0)
    for x in (-1.0, 1.0):
        m.box((0.18, 2.4, 0.18), WOOD, T(x, 0, 0))
    m.gable(2.6, 2.0, 0.8, ROOF_BROWN, WOOD, T(0, 2.4, 0))


@model("crate", 0.7, ao=(1.0, 0.8))
def crate(m):
    m.box((1.0, 1.0, 1.0), WOOD_LIGHT)
    m.box((1.04, 0.12, 1.04), WOOD_DARK, T(0, 0.44, 0))


@model("barrel", 0.5, ao=(1.1, 0.8))
def barrel(m):
    m.frustum(0.42, 0.46, 0.55, 8, WOOD)
    m.frustum(0.46, 0.42, 0.55, 8, WOOD, T(0, 0.55, 0))
    m.frustum(0.47, 0.47, 0.08, 8, WOOD_DARK, T(0, 0.51, 0))


@model("fence", 2.0, ao=(1.3, 0.8))
def fence(m):
    for x in (-2.0, 0.0, 2.0):
        m.box((0.16, 1.3, 0.16), WOOD, T(x, 0, 0))
    for y in (0.45, 0.95):
        m.box((4.2, 0.12, 0.08), WOOD_LIGHT, T(0, y, 0))


@model("mine_support", 3.5, ao=(4.0, 0.7))
def mine_support(m):
    for x in (-3.2, 3.2):
        m.box((0.4, 4.2, 0.4), WOOD, T(x, 0, 0))
        m.box((0.2, 1.8, 0.2), WOOD_DARK, T(x * 0.82, 3.3, 0) @ Rz(np.sign(x) * 0.8))
    m.box((7.2, 0.45, 0.5), WOOD_DARK, T(0, 4.2, 0))


@model("arena_wall", 4.0, [("box", 0, 0, 0, 8.0, 1.8, 0.8)], ao=(1.8, 0.75))
def arena_wall(m):
    m.box((8.0, 1.5, 0.8), (0.64, 0.58, 0.48))
    m.box((8.2, 0.3, 1.0), (0.50, 0.45, 0.38), T(0, 1.5, 0))


@model("arena_stand", 5.0, [("box", 0, 0, -3.0, 10.0, 4.0, 6.0)], ao=(4.0, 0.7))
def arena_stand(m):
    for i in range(4):
        m.box((10.0, 1.0 * (i + 1), 1.5), (0.62, 0.57, 0.48), T(0, 0, -0.75 - 1.5 * i), top=(0.70, 0.65, 0.55))
    for x in (-5.0, 5.0):
        m.box((0.6, 4.6, 6.0), (0.50, 0.46, 0.38), T(x, 0, -3.0))


@model("campfire", 1.2, ao=(0.6, 0.8))
def campfire(m):
    for i in range(8):
        a = i * np.pi / 4
        m.blob((0.28, 0.18, 0.24), ROCK_GREY, T(np.cos(a) * 0.9, 0.1, np.sin(a) * 0.9), subdiv=0, noise=0.1)
    for a in (0.0, 1.05, 2.1):
        m.frustum(0.1, 0.1, 1.4, 5, WOOD_DARK, Ry(a) @ T(0, 0.15, 0) @ Rz(np.pi / 2) @ T(0, -0.7, 0))
    m.blob((0.45, 0.25, 0.45), LAVA, T(0, 0.15, 0), subdiv=0, noise=0.2, part="glow", jitter=0.0)
