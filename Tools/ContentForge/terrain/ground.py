"""Ground layer weights per heightmap vertex, packed as the blend splat the client reads.

splat.png texel (x = column, y = row): R = first layer index, G = second layer index,
B = weight of the second layer (0..255), A = macro brightness variation (128 = neutral).
"""
import numpy as np

from city import cityground
from .geo import polyline_dist, smoothstep
from .noise import fbm

PALETTES = {
    "zone_021": ["grass", "meadow", "dirt", "cobble", "paving", "rock", "sand", "forest_floor", "mud"],
    "zone_001": ["dry_grass", "red_sand", "cracked_earth", "red_rock", "paving", "cobble", "sand", "mud", "dirt"],
    "zone_002": ["grass", "meadow", "forest_floor", "dirt", "cobble", "paving", "rock", "sand", "mud"],
    "zone_011": ["snow", "rock", "snow_path", "ice", "forest_floor", "dirt", "mud", "paving"],
    "zone_030": ["grass", "meadow", "farmland", "dirt", "cobble", "paving", "rock", "mud", "sand"],
    "zone_032": ["cave_rock", "gravel", "lava_crack", "dirt"],
    "zone_071": ["dry_grass", "grass", "dirt", "rock", "cobble", "sand", "mud", "cracked_earth"],
    "zone_072": ["forest_floor", "grass", "meadow", "dirt", "rock", "cobble", "sand", "mud"],
    "zone_073": ["badland_dirt", "rock", "gravel", "dry_grass", "cracked_earth", "cobble", "dirt"],
    "zone_048": ["sand", "paving", "cobble", "rock", "grass", "dirt"],
    "zone_081": ["cave_rock", "gravel", "dirt"],
    "zone_082": ["grass", "meadow", "paving", "cobble", "forest_floor", "rock", "dirt"],
    "zone_061": ["grass", "dry_grass", "dirt", "rock", "cobble", "gravel"],
}


class Painter:
    def __init__(self, hf, layout, scatter):
        self.hf = hf
        self.lay = layout
        self.sc = scatter
        self.names = PALETTES[hf.stem]
        self.w = {n: np.zeros_like(hf.H) for n in self.names}
        self.X, self.Z = hf.X, hf.Z

    def fb(self, scale, k, octaves=4):
        return fbm(self.X / scale, self.Z / scale, self.hf.seed + 700 + k, octaves)

    def base(self, name):
        self.w[name][:] = 1.0

    def paint(self, name, alpha):
        a = np.clip(alpha, 0.0, 1.0)
        for n in self.names:
            self.w[n] *= 1 - a
        self.w[name] += a

    def road_dist(self):
        d = np.full_like(self.hf.H, 1e6)
        for pts in self.hf.roads:
            d = np.minimum(d, polyline_dist(self.X, self.Z, pts))
        return d

    def roads(self, core="cobble", edge="dirt"):
        d = self.road_dist()
        jag = 0.8 * self.fb(12, 50, 2)
        self.paint(edge, smoothstep(7.5, 4.5, d + jag))
        self.paint(core, smoothstep(4.2, 2.6, d + jag))
        for pts, hw, mat in self.lay.streets:
            ds = polyline_dist(self.X, self.Z, pts) + jag
            self.paint(mat if mat in self.w else core, smoothstep(hw + 1.0, hw - 1.0, ds))
        for c, r, mat in self.lay.paved:
            if mat in self.w:
                self.paint(mat, smoothstep(r + 1.5, r - 1.5, self.hf.g.dist(c) + jag))

    def water(self, shore="sand", bed="mud"):
        hf = self.hf
        if hf.level is None:
            return
        wet = ~hf.frozen
        self.paint(shore, smoothstep(hf.level + 1.6, hf.level + 0.6, hf.H) * wet)
        self.paint(bed, smoothstep(hf.level + 0.1, hf.level - 0.6, hf.H) * wet)
        self.paint(shore, smoothstep(5.0, 1.0, hf.pool_sd))
        self.paint(bed, smoothstep(0.5, -1.5, hf.pool_sd))

    def slopes(self, rock="rock", dirt="dirt", lo=20.0, hi=32.0):
        s = self.hf.slope
        if dirt is not None:
            self.paint(dirt, smoothstep(lo - 6, lo, s) * 0.8)
        self.paint(rock, smoothstep(hi - 5, hi + 3, s))

    def encode(self):
        stack = np.stack([self.w[n] for n in self.names])
        order = np.argsort(-stack, axis=0)
        a, b = order[0], order[1]
        wa = np.take_along_axis(stack, a[None], 0)[0]
        wb = np.take_along_axis(stack, b[None], 0)[0]
        t = wb / np.maximum(wa + wb, 1e-6)
        b = np.where(t < 0.02, a, b)
        t = np.where(t < 0.02, 0.0, t)
        var = 128 + 44 * self.fb(110, 90, 4) + 18 * self.fb(26, 91, 3)
        out = np.empty(self.hf.H.shape + (4,), dtype=np.uint8)
        out[..., 0] = a
        out[..., 1] = b
        out[..., 2] = np.round(t * 255)
        out[..., 3] = np.clip(np.round(var), 0, 255)
        return out


def temperate(p, forest_mat="forest_floor"):
    p.base("grass")
    p.paint("meadow", smoothstep(0.05, 0.3, p.fb(180, 1)) * 0.9)
    p.paint("dirt", smoothstep(0.45, 0.65, p.fb(60, 2)) * 0.5)
    if forest_mat in p.w:
        p.paint(forest_mat, smoothstep(0.25, 0.6, p.sc.forest) * (0.35 + 0.45 * smoothstep(-0.3, 0.3, p.fb(30, 3))))
    p.slopes()
    p.water()
    p.roads()


def g_001(p):
    b = p.hf
    p.base("dry_grass")
    p.paint("red_sand", smoothstep(0.0, 0.3, p.fb(220, 1)) * 0.9)
    p.paint("cracked_earth", smoothstep(0.35, 0.6, p.fb(140, 2)) * 0.85)
    p.paint("dirt", smoothstep(0.5, 0.7, p.fb(50, 4)) * 0.4)
    p.paint("red_sand", smoothstep(0.3, 0.8, b.mesa) * 0.8)
    p.slopes("red_rock", "red_sand", 18, 26)
    p.water()
    p.roads("cobble", "red_sand")


def g_011(p):
    b = p.hf
    p.base("snow")
    p.paint("forest_floor", smoothstep(0.35, 0.8, p.sc.forest) * 0.35 * smoothstep(0.0, 0.4, p.fb(25, 3)))
    p.slopes("rock", None, 0, 34)
    p.paint("ice", b.frozen.astype(float))
    p.paint("mud", smoothstep(b.level + 0.1, b.level - 0.6, b.H) * ~b.frozen)
    p.roads("snow_path", "snow_path")


def g_030(p):
    temperate(p, None)
    for c, u, hx, hz in p.lay.fields:
        rx, rz = p.X - c[0], p.Z - c[1]
        a = np.abs(rx * u[0] + rz * u[1])
        b = np.abs(-rx * u[1] + rz * u[0])
        p.paint("farmland", smoothstep(hx + 1, hx - 1, a) * smoothstep(hz + 1, hz - 1, b))


def g_indoor(p, extra=None):
    b = p.hf
    p.base("cave_rock")
    p.paint("dirt", smoothstep(0.0, 0.5, p.fb(40, 1)) * 0.7 * smoothstep(0.0, -4.0, b.floor_sd))
    p.paint("gravel", smoothstep(8.0, 3.0, p.road_dist()) * 0.8)
    if extra:
        extra(p)
    p.paint("cave_rock", smoothstep(-2.0, 2.0, b.floor_sd) * 0.7 + smoothstep(24, 34, b.slope))


def lava(p):
    b = p.hf
    hot = smoothstep(0.25, 0.55, p.fb(70, 2)) * smoothstep(-4.0, -12.0, b.floor_sd)
    hot = np.maximum(hot, smoothstep(70, 40, b.g.dist((256, 460))) * 0.9)
    p.paint("lava_crack", hot)


def g_071(p):
    p.base("dry_grass")
    p.paint("grass", smoothstep(-0.1, 0.45, p.fb(260, 1) + 0.25 * p.fb(40, 5)) * 0.8)
    p.paint("dirt", smoothstep(0.35, 0.7, p.fb(70, 6)) * 0.45)
    p.paint("cracked_earth", smoothstep(0.45, 0.7, p.fb(160, 2)) * 0.7)
    p.slopes()
    p.water()
    p.roads()


def g_073(p):
    p.base("badland_dirt")
    p.paint("gravel", smoothstep(0.2, 0.5, p.fb(120, 1)) * 0.7)
    p.paint("dry_grass", smoothstep(0.35, 0.6, p.fb(200, 2)) * 0.6)
    p.paint("cracked_earth", smoothstep(0.4, 0.65, p.fb(90, 3)) * 0.7)
    p.slopes("rock", "gravel", 14, 24)
    p.roads("cobble", "dirt")


def g_048(p):
    b = p.hf
    r = b.g.dist((128, 128))
    p.base("grass")
    p.paint("dirt", smoothstep(100, 92, r))
    p.paint("rock", smoothstep(88, 94, r) * smoothstep(118, 110, r))
    p.paint("paving", smoothstep(88, 85, r))
    p.roads("cobble", "dirt")
    p.paint("sand", smoothstep(61, 59, r))


def g_061(p):
    p.base("grass")
    p.paint("dry_grass", smoothstep(0.1, 0.4, p.fb(200, 1)) * 0.8)
    p.paint("gravel", smoothstep(0.5, 0.7, p.fb(60, 2)) * 0.5)
    p.slopes()
    p.roads()


def g_082(p):
    b = p.hf
    p.base("grass")
    p.paint("meadow", smoothstep(0.0, 0.3, p.fb(60, 1)) * 0.8)
    p.paint("forest_floor", smoothstep(2, 12, b.floor_sd) * 0.8)
    p.paint("dirt", smoothstep(0.4, 0.6, p.fb(25, 2)) * 0.5)
    p.slopes()
    p.roads("paving", "dirt")
    p.paint("paving", smoothstep(34, 30, b.g.dist((128, 225))))


GROUND = {
    "zone_021": temperate, "zone_002": temperate, "zone_072": temperate, "zone_001": g_001, "zone_011": g_011,
    "zone_030": g_030, "zone_071": g_071, "zone_073": g_073, "zone_048": g_048, "zone_061": g_061,
    "zone_082": g_082,
    "zone_032": lambda p: g_indoor(p, lava),
    "zone_081": g_indoor,
}


def paint(hf, layout, scatter):
    p = Painter(hf, layout, scatter)
    GROUND[hf.stem](p)
    if layout.city:
        cityground.paint(p, layout.city)
    return p.names, p.encode()
