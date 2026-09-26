"""Software terrain renderer: lit ground map, top-down minimaps and voxel-space perspective views."""
import json
import math
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

from paint import value_noise

CELL = 4.0
NO_TILE_LOW = 255
HIGH_SHIFT = 3
LOW_BITS = 8

TREE_WORDS = ("tree", "pine", "birch", "oak", "bush", "shrub", "palm", "fir", "spruce", "willow", "cedar", "hedge")
ROCK_WORDS = ("rock", "stone", "boulder", "cliff", "crag")
BUILD_WORDS = ("wall", "house", "tower", "gate", "fort", "castle", "hut", "tent", "keep", "temple", "shrine", "bridge",
               "stall", "barn", "mill", "church", "chapel", "ruin", "pillar", "column", "statue", "fence", "palisade")
LIGHT_WORDS = ("torch", "lamp", "lantern", "brazier", "fire", "campfire", "candle")


def srgb_to_lin(c):
    c = np.asarray(c, np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def lin_to_srgb(c):
    c = np.clip(c, 0, None)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def bilinear(grid, x, z):
    """Sample grid[z, x] at float indices with edge clamping."""
    n_z, n_x = grid.shape[:2]
    x = np.clip(x, 0, n_x - 1.001)
    z = np.clip(z, 0, n_z - 1.001)
    x0 = np.floor(x).astype(np.int32)
    z0 = np.floor(z).astype(np.int32)
    fx = (x - x0).astype(np.float32)
    fz = (z - z0).astype(np.float32)
    if grid.ndim == 3:
        fx = fx[..., None]
        fz = fz[..., None]
    a = grid[z0, x0]
    b = grid[z0, x0 + 1]
    c = grid[z0 + 1, x0]
    d = grid[z0 + 1, x0 + 1]
    return (a * (1 - fx) + b * fx) * (1 - fz) + (c * (1 - fx) + d * fx) * fz


def upsample(grid, n2, up, interp=cv2.INTER_CUBIC):
    coords = np.arange(n2, dtype=np.float32) / up
    mx = np.broadcast_to(coords[None, :], (n2, n2)).copy()
    mz = np.broadcast_to(coords[:, None], (n2, n2)).copy()
    return cv2.remap(grid.astype(np.float32), mx, mz, interp, borderMode=cv2.BORDER_REPLICATE)


def mirror(v, n):
    period = 2 * (n - 1)
    v = np.mod(v, period)
    return np.where(v > n - 1, period - v, v)


def load_heightmap(path):
    raw = np.asarray(Image.open(path).convert("RGBA"), np.uint8)
    n = raw.shape[0]
    return np.ascontiguousarray(raw).view("<f4").reshape(n, n).astype(np.float32)


def load_ground(folder, n):
    splat_p, tiles_p = folder / "splat.png", folder / "tiles.png"
    if not splat_p.exists() or not tiles_p.exists():
        return None
    splat = np.asarray(Image.open(splat_p).convert("RGBA"), np.int32)
    tiles = np.asarray(Image.open(tiles_p).convert("RGB"), np.float32) / 255.0
    px = tiles.shape[1]
    count = tiles.shape[0] // px
    means = tiles[: count * px].reshape(count, px, px, 3).mean(axis=(1, 2))
    r, g, b, a = splat[..., 0], splat[..., 1], splat[..., 2], splat[..., 3]
    hi1, hi2 = b >> HIGH_SHIFT, a >> HIGH_SHIFT
    l1 = r | (hi1 << LOW_BITS)
    l2 = g | (hi2 << LOW_BITS)
    none1 = (r == NO_TILE_LOW) & (hi1 == 0)
    none2 = (g == NO_TILE_LOW) & (hi2 == 0)
    c1 = means[np.clip(np.where(none1, 0, l1), 0, count - 1)]
    c2 = means[np.clip(np.where(none2, 0, l2), 0, count - 1)]
    col = np.where(none2[..., None], c1, np.minimum(c1 + c2, 1.0))
    if col.shape[0] != n:
        col = cv2.resize(col.astype(np.float32), (n, n), interpolation=cv2.INTER_LINEAR)
    return srgb_to_lin(col).astype(np.float32)


def load_water(folder, n):
    level = np.full((n, n), -1e9, np.float32)
    p = folder / "water.json"
    if not p.exists():
        return level
    for item in json.loads(p.read_text(encoding="utf-8-sig")):
        verts = item.get("verts") or []
        if not verts:
            continue
        lv = float(item.get("level_y", verts[0][1] if len(verts[0]) > 1 else 0.0))
        xs = [v[0] / CELL for v in verts]
        zs = [v[2] / CELL for v in verts]
        pts = np.array([[x, z] for x, z in zip(xs, zs)], np.float32)
        mask = np.zeros((n, n), np.uint8)
        if len(pts) >= 3:
            cv2.fillPoly(mask, [np.round(pts * 8).astype(np.int32)], 1, lineType=cv2.LINE_8, shift=3)
        level = np.where(mask > 0, np.maximum(level, lv), level)
    return level


def load_props(folder):
    p = folder / "placements.json"
    if not p.exists():
        return []
    out = []
    for o in json.loads(p.read_text(encoding="utf-8-sig")):
        pos = o.get("p") or [0, 0, 0]
        sc = o.get("s") or [1, 1, 1]
        out.append((str(o.get("name", "")).lower(), float(pos[0]), float(pos[1]), float(pos[2]), float(max(sc[0], sc[2])), float(sc[1])))
    return out


BIOME_GROUND = {
    "temperate": ("#4f6b2e", "#6f7a3c", "#7a7466", "#8c8a80"),
    "arid": ("#9a6a3a", "#b88a52", "#8a4a2a", "#c8a070"),
    "green": ("#3f6a2a", "#5a7a34", "#6a6a5a", "#8a8a80"),
    "snow": ("#e6ecf2", "#c8d4e0", "#6a7480", "#ffffff"),
    "castle": ("#5a7030", "#7a7a40", "#7a7466", "#8c8a80"),
    "underground": ("#2a2220", "#3a2e28", "#1a1414", "#5a2a18"),
    "war": ("#7a7440", "#8a7a4a", "#6a6458", "#8c8a80"),
    "contested": ("#34562a", "#4a6a30", "#5a5a4a", "#6a6a60"),
    "border": ("#6a6660", "#7a746a", "#4a4642", "#8a8a80"),
    "sand": ("#c8a878", "#b89868", "#8a7a6a", "#d8c098"),
    "instance": ("#4a4640", "#5a5448", "#3a3632", "#6a665e"),
}


def biome_key(text):
    t = (text or "").lower()
    for k in ("underground", "snow", "arid", "green", "castle", "war", "contested", "border", "sand", "instance"):
        if k in t:
            return k
    return "temperate"


def hexlin(h):
    h = h.lstrip("#")
    return srgb_to_lin(np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)], np.float32))


def procedural_ground(h, biome):
    low, mid, rock, peak = (hexlin(c) for c in BIOME_GROUND[biome_key(biome)])
    gz, gx = np.gradient(h, CELL)
    slope = np.sqrt(gx * gx + gz * gz)
    hn = (h - h.min()) / max(1e-3, h.max() - h.min())
    t = np.clip(hn * 1.6, 0, 1)[..., None]
    col = low * (1 - t) + mid * t
    s = np.clip((slope - 0.35) / 0.4, 0, 1)[..., None]
    col = col * (1 - s) + rock * s
    p = np.clip((hn - 0.85) / 0.15, 0, 1)[..., None]
    return (col * (1 - p) + peak * p).astype(np.float32)


class Terrain:
    def __init__(self, folder, zone, up=2):
        folder = Path(folder)
        self.zone = zone
        self.h = load_heightmap(folder / "heightmap.png")
        self.n = self.h.shape[0]
        self.extent = (self.n - 1) * CELL
        ground = load_ground(folder, self.n)
        self.ground = ground if ground is not None else procedural_ground(self.h, zone.get("biome", ""))
        self.water = load_water(folder, self.n)
        design_water = (zone.get("water") or {}).get("level")
        if not (self.water > -1e8).any() and design_water is not None:
            self.water = np.where(self.h < design_water, np.float32(design_water), np.float32(-1e9))
        self.props = load_props(folder)
        self.indoor = bool(zone.get("indoor"))
        self.up = up
        self.res = CELL / up
        self._build_grid()

    def _build_grid(self):
        n2 = (self.n - 1) * self.up + 1
        self.n2 = n2
        self.gh = upsample(self.h, n2, self.up)
        col = upsample(self.ground, n2, self.up, cv2.INTER_LINEAR)
        detail = value_noise(n2, max(8, n2 // 6), 17, 3)
        col = col * (0.86 + 0.28 * detail)[..., None]
        self.gcol = col.astype(np.float32)
        wl = upsample(self.water, n2, self.up, cv2.INTER_NEAREST)
        self.gwater = np.where(wl > self.gh, wl, np.float32(-1e9)).astype(np.float32)
        self.canopy = np.zeros((n2, n2), np.float32)
        self.pcol = np.zeros((n2, n2, 3), np.float32)
        self.pmask = np.zeros((n2, n2), np.float32)
        self.lights = []
        rng = np.random.default_rng(5)
        for name, x, y, z, s, sy in self.props:
            if any(w in name for w in LIGHT_WORDS):
                self.lights.append((x, z))
                continue
            if any(w in name for w in TREE_WORDS):
                dark = "pine" in name or "fir" in name or "spruce" in name
                radius, height = 3.2 * s, 9.0 * sy
                tint = hexlin("#1f3a1c" if dark else ("#6a8a3a" if "birch" in name else "#2f5424"))
                self._stamp(x, z, radius, height, tint * (0.8 + 0.4 * rng.random()), round_top=True)
            elif any(w in name for w in ROCK_WORDS):
                self._stamp(x, z, 2.5 * s, 2.5 * sy, hexlin("#6a6660"), round_top=True)
            elif any(w in name for w in BUILD_WORDS):
                self._stamp(x, z, 4.0 * s, 6.0 * sy, hexlin("#8a8074"), round_top=False)
            elif name:
                self._stamp(x, z, 1.5 * s, 1.5 * sy, hexlin("#6a6258"), round_top=True)

    def _stamp(self, x, z, radius, height, tint, round_top):
        gx, gz = x / self.res, z / self.res
        r = max(1.0, radius / self.res)
        x0, x1 = int(max(0, gx - r - 1)), int(min(self.n2 - 1, gx + r + 1))
        z0, z1 = int(max(0, gz - r - 1)), int(min(self.n2 - 1, gz + r + 1))
        if x1 <= x0 or z1 <= z0:
            return
        zz, xx = np.mgrid[z0:z1 + 1, x0:x1 + 1].astype(np.float32)
        d = np.sqrt((xx - gx) ** 2 + (zz - gz) ** 2) / r
        inside = d < 1
        if round_top:
            bump = height * np.sqrt(np.clip(1 - d * d, 0, 1))
        else:
            bump = np.where(np.maximum(np.abs(xx - gx), np.abs(zz - gz)) / r < 0.8, height, 0.0)
            inside = bump > 0
        sl = (slice(z0, z1 + 1), slice(x0, x1 + 1))
        higher = inside & (bump > self.canopy[sl])
        self.canopy[sl] = np.where(higher, bump, self.canopy[sl])
        self.pcol[sl] = np.where(higher[..., None], tint, self.pcol[sl])
        self.pmask[sl] = np.maximum(self.pmask[sl], inside.astype(np.float32))

    def light(self, sun_dir, sun_col, amb_col, shadow_steps=56):
        """Bakes a lit colour map (linear RGB) for the given sun; sun_dir points toward the sun (x, y, z)."""
        top = self.gh + self.canopy
        gz, gx = np.gradient(top, self.res)
        nrm = np.dstack([-gx, np.ones_like(gx), -gz])
        nrm /= np.linalg.norm(nrm, axis=2, keepdims=True)
        sd = np.asarray(sun_dir, np.float32)
        sd = sd / np.linalg.norm(sd)
        lam = np.clip(nrm @ sd, 0, 1)
        shadow = np.ones_like(top)
        if sd[1] > 0.02:
            horiz = math.hypot(sd[0], sd[2])
            step = self.res * 1.5
            dxs, dzs = sd[0] / max(horiz, 1e-6), sd[2] / max(horiz, 1e-6)
            rise = sd[1] / max(horiz, 1e-6)
            zz, xx = np.mgrid[0:self.n2, 0:self.n2].astype(np.float32)
            dist = 0.0
            for k in range(1, shadow_steps + 1):
                dist = step * (k ** 1.35)
                sx = xx + dxs * dist / self.res
                sz = zz + dzs * dist / self.res
                hs = bilinear(top, sx, sz)
                occ = hs - (top + rise * dist)
                shadow = np.minimum(shadow, np.clip(1 - occ / (1.5 + dist * 0.02), 0, 1))
        ao = np.clip(1 - (cv2.GaussianBlur(top, (0, 0), 6) - top) * 0.04, 0.55, 1.1)
        base = np.where(self.pmask[..., None] > 0.5, self.pcol, self.gcol)
        sun = np.asarray(sun_col, np.float32)
        amb = np.asarray(amb_col, np.float32)
        lit = base * (amb[None, None, :] * ao[..., None] * (0.6 + 0.4 * nrm[..., 1:2]) + sun[None, None, :] * (lam * shadow)[..., None])
        self.lit = lit.astype(np.float32)
        self.top = top.astype(np.float32)
        return self.lit

    def height_at(self, x, z):
        return float(bilinear(self.gh, np.array([x / self.res]), np.array([z / self.res]))[0])


def minimap(t, size, sun_dir=(-0.45, 0.75, 0.5), water_deep="#1d3852", water_shallow="#3a7a8a"):
    if not hasattr(t, "lit"):
        t.light(sun_dir, (1.25, 1.18, 1.05), (0.42, 0.46, 0.55))
    lit = t.lit
    wet = t.gwater > -1e8
    depth = np.where(wet, t.gwater - t.gh, 0)
    wd = np.clip(depth / 6.0, 0, 1)[..., None]
    wcol = hexlin(water_shallow) * (1 - wd) + hexlin(water_deep) * wd
    col = np.where(wet[..., None], wcol * (0.9 + 0.2 * np.clip(lit.mean(axis=2, keepdims=True), 0, 1)), lit)
    shore = cv2.GaussianBlur(wet.astype(np.float32), (0, 0), 1.2)
    edge = np.clip(shore * (1 - shore) * 4, 0, 1)[..., None]
    col = col * (1 - edge * 0.35) + hexlin("#d8d0a8") * edge * 0.35
    srgb = lin_to_srgb(col)
    img = np.flipud(srgb)
    img = cv2.resize(img.astype(np.float32), (size, size), interpolation=cv2.INTER_AREA)
    return Image.fromarray((np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB")


class Sky:
    def __init__(self, zenith, horizon, sun_dir, sun_col, glow_col, night=False, clouds=0.4, fog_dist=900.0,
                 fog_col=None, stars=False, indoor=False):
        self.zenith = hexlin(zenith)
        self.horizon = hexlin(horizon)
        self.sun_dir = np.asarray(sun_dir, np.float32) / np.linalg.norm(sun_dir)
        self.sun_col = np.asarray(sun_col, np.float32)
        self.glow = hexlin(glow_col)
        self.night = night
        self.clouds = clouds
        self.fog_dist = fog_dist
        self.fog_col = hexlin(fog_col) if fog_col else self.horizon
        self.stars = stars
        self.indoor = indoor

    def colour(self, dirs, seed=3):
        up = np.clip(dirs[..., 1], -1, 1)
        t = np.clip(up, 0, 1) ** 0.55
        col = self.horizon * (1 - t[..., None]) + self.zenith * t[..., None]
        cosang = np.clip(dirs @ self.sun_dir, -1, 1)
        glow = np.clip(cosang, 0, 1) ** 8 * 0.9 + np.clip(cosang, 0, 1) ** 64 * 2.5
        col = col + self.glow * glow[..., None]
        disc = np.clip((cosang - 0.9994) / 0.0003, 0, 1)
        col = col + self.sun_col * disc[..., None] * (1.0 if not self.night else 0.6)
        if self.clouds > 0 and not self.indoor:
            az = np.arctan2(dirs[..., 0], dirs[..., 2])
            el = np.clip(up, 0.01, 1)
            u = (az / (2 * math.pi) + 0.5) * 6
            v = 1.0 / (el + 0.08)
            h, w = dirs.shape[:2]
            noise = value_noise(512, 8, seed, 5)
            ui = (np.mod(u * 85, 511)).astype(np.int32)
            vi = (np.mod(v * 40, 511)).astype(np.int32)
            c = np.clip((noise[vi, ui] - (0.62 - self.clouds * 0.3)) * 3.2, 0, 1) * np.clip(up * 6, 0, 1)
            lit_side = self.glow * 0.8 + self.horizon * 0.6 + np.clip(cosang, 0, 1)[..., None] ** 3 * self.sun_col * 0.3
            cloud_col = lit_side * (0.35 if self.night else 1.0)
            col = col * (1 - c[..., None] * 0.85) + cloud_col * c[..., None] * 0.85
        if self.stars:
            h, w = dirs.shape[:2]
            rng = np.random.default_rng(seed + 11)
            star = np.zeros((h, w), np.float32)
            count = h * w // 350
            ys = rng.integers(0, h, count)
            xs = rng.integers(0, w, count)
            star[ys, xs] = rng.random(count) ** 3 * 2.5
            star = cv2.GaussianBlur(star, (0, 0), 0.6)
            col = col + (star * np.clip(up * 4, 0, 1))[..., None] * np.array([0.9, 0.95, 1.1], np.float32)
        return col


def look_dirs(w, h, yaw, pitch, fov_deg):
    focal = (w / 2) / math.tan(math.radians(fov_deg) / 2)
    cy, sy = math.cos(yaw), math.sin(yaw)
    cp, sp = math.cos(pitch), math.sin(pitch)
    fwd = np.array([sy * cp, -sp, cy * cp], np.float32)
    right = np.array([cy, 0, -sy], np.float32)
    up = np.cross(fwd, right)
    xs = (np.arange(w, dtype=np.float32) + 0.5 - w / 2) / focal
    ys = (h / 2 - (np.arange(h, dtype=np.float32) + 0.5)) / focal
    d = fwd[None, None, :] + xs[None, :, None] * right[None, None, :] + ys[:, None, None] * up[None, None, :]
    return d / np.linalg.norm(d, axis=2, keepdims=True), focal


def render_view(t, sky, cam, target, w, h, fov=55.0, steps=1400, emissive=None, exposure=1.0):
    """Voxel-space ray cast of the lit map. cam and target are (x, y, z) in zone metres."""
    cam = np.asarray(cam, np.float32)
    target = np.asarray(target, np.float32)
    dv = target - cam
    yaw = math.atan2(dv[0], dv[2])
    pitch = math.atan2(-dv[1], math.hypot(dv[0], dv[2]))
    dirs, focal = look_dirs(w, h, yaw, pitch, fov)
    top = t.top
    water = t.gwater
    surf = np.maximum(top, water)
    n2 = t.n2
    res = t.res
    near, far = 1.5, max(t.extent * 2.2, 1500.0)
    dist = near * (far / near) ** (np.arange(steps, dtype=np.float32) / (steps - 1))
    col_dirs = dirs[h // 2]
    hx = col_dirs[:, 0] / np.maximum(np.hypot(col_dirs[:, 0], col_dirs[:, 2]), 1e-6)
    hz = col_dirs[:, 2] / np.maximum(np.hypot(col_dirs[:, 0], col_dirs[:, 2]), 1e-6)
    cy_, sy_ = math.cos(yaw), math.sin(yaw)
    cp_, sp_ = math.cos(pitch), math.sin(pitch)
    fwd = np.array([sy_ * cp_, -sp_, cy_ * cp_], np.float32)
    right = np.array([cy_, 0, -sy_], np.float32)
    upv = np.cross(fwd, right)
    rows = np.zeros((steps, w), np.float32)
    ybuf = np.full((steps, w), float(h), np.float32)
    cur = np.full(w, float(h), np.float32)
    for k in range(steps):
        d = dist[k]
        px = cam[0] + hx * d
        pz = cam[2] + hz * d
        gx = mirror(px / res, n2)
        gz = mirror(pz / res, n2)
        hh = bilinear(surf, gx, gz)
        vy = hh - cam[1]
        zc = hx * d * fwd[0] + vy * fwd[1] + hz * d * fwd[2]
        yc = hx * d * upv[0] + vy * upv[1] + hz * d * upv[2]
        row = np.where(zc > 0.1, h / 2 - focal * yc / np.maximum(zc, 0.1), float(h))
        rows[k] = row
        cur = np.minimum(cur, row)
        ybuf[k] = cur
    ybuf = np.clip(ybuf, 0, h)
    rr = np.arange(h, dtype=np.float32) + 0.5
    kidx = np.empty((h, w), np.int32)
    for i in range(w):
        kidx[:, i] = np.searchsorted(-ybuf[:, i], -rr, side="left")
    ground = kidx < steps
    kc = np.clip(kidx, 0, steps - 1)
    prev = np.where(kc > 0, ybuf[np.maximum(kc - 1, 0), np.arange(w)[None, :]], float(h))
    rowk = rows[kc, np.arange(w)[None, :]]
    tt = np.clip((prev - rr[:, None]) / np.maximum(prev - rowk, 1e-3), 0, 1)
    d0 = np.where(kc > 0, dist[np.maximum(kc - 1, 0)], near)
    dd = d0 + (dist[kc] - d0) * tt
    px = cam[0] + hx[None, :] * dd
    pz = cam[2] + hz[None, :] * dd
    gx = mirror(px / res, n2)
    gz = mirror(pz / res, n2)
    lit = bilinear(t.lit, gx, gz)
    detail = detail_tile()
    di = (np.mod(px * 1.7, 255)).astype(np.int32)
    dj = (np.mod(pz * 1.7, 255)).astype(np.int32)
    fade = np.clip(1 - dd / 400.0, 0, 1)[..., None]
    lit = lit * (1 + (detail[dj, di][..., None] - 0.5) * 0.45 * fade)
    wl = bilinear(water, gx, gz)
    th = bilinear(top, gx, gz)
    wet = (wl > th) & (wl > -1e8)
    sky_img = sky.colour(dirs)
    refl = dirs.copy()
    refl[..., 1] = np.abs(refl[..., 1])
    refl_col = sky.colour(refl, seed=4)
    cos_v = np.clip(-dirs[..., 1], 0.001, 1)
    fres = 0.04 + 0.96 * (1 - cos_v) ** 5
    depth = np.clip((wl - th) / 5.0, 0, 1)[..., None]
    deep = hexlin("#0c2430") * depth + hexlin("#2a5a58") * (1 - depth)
    under = lit * 0.35 * (1 - depth) + deep * np.asarray(sky.sun_col, np.float32).mean() * 0.25
    wcol = under * (1 - fres[..., None]) + refl_col * fres[..., None]
    surf_col = np.where(wet[..., None], wcol, lit)
    if emissive is not None:
        surf_col = surf_col + bilinear(emissive, gx, gz)
    fog = 1 - np.exp(-dd / sky.fog_dist)
    sun_side = np.clip(dirs @ sky.sun_dir, 0, 1) ** 4
    fog_col = sky.fog_col * (1 - sun_side[..., None] * 0.5) + sky.glow * sun_side[..., None] * 0.9
    surf_col = surf_col * (1 - fog[..., None]) + fog_col * fog[..., None]
    out = np.where(ground[..., None], surf_col, sky_img)
    return out * exposure


_detail = []


def detail_tile():
    if not _detail:
        _detail.append(value_noise(256, 16, 23, 4))
    return _detail[0]


def grade(img, warm=(1.0, 1.0, 1.0), sat=1.1, contrast=1.05, vignette=0.35, bloom=0.25):
    x = img * np.asarray(warm, np.float32)
    bright = np.clip(x - 0.9, 0, None)
    x = x + cv2.GaussianBlur(bright, (0, 0), max(2, x.shape[1] / 180)) * bloom * 3
    x = x / (1 + x * 0.35) * 1.25
    lum = x.mean(axis=2, keepdims=True)
    x = lum + (x - lum) * sat
    s = lin_to_srgb(x)
    s = (s - 0.5) * contrast + 0.5
    h, w = s.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    d = np.sqrt(((xx - w / 2) / (w / 2)) ** 2 + ((yy - h / 2) / (h / 2)) ** 2)
    s = s * (1 - vignette * np.clip(d - 0.55, 0, 1) ** 1.5)[..., None]
    return np.clip(s, 0, 1)


def to_image(srgb, size=None):
    img = Image.fromarray((srgb * 255 + 0.5).astype(np.uint8), "RGB")
    if size and img.size != tuple(size):
        img = img.resize(tuple(size), Image.LANCZOS)
    return img
