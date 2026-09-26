"""Ground target symbols: brightness is the additive alpha (see Client/shaders/target_symbol.gdshader)."""
import math

import numpy as np
from PIL import Image

from paint import blur, grid, poly_mask
from sheets import grid_sheet

S = 256


def polar():
    x, y = grid(S)
    dx, dy = x - 0.5, y - 0.5
    return np.sqrt(dx * dx + dy * dy), np.arctan2(dy, dx)


def band(r, center, width, soft=0.006):
    return np.clip(1 - (np.abs(r - center) - width / 2) / soft, 0, 1)


def ring_plane():
    r, a = polar()
    v = band(r, 0.44, 0.03) * 0.95
    v = np.maximum(v, band(r, 0.385, 0.012) * 0.7)
    ticks = (np.abs(((a / (2 * math.pi) * 24) % 1) - 0.5) > 0.42) * band(r, 0.41, 0.03)
    v = np.maximum(v, ticks * 0.8)
    chev = np.zeros_like(v)
    for k in range(4):
        ang = k * math.pi / 2 + math.pi / 4
        tip = (0.5 + math.cos(ang) * 0.3, 0.5 + math.sin(ang) * 0.3)
        left = (0.5 + math.cos(ang - 0.12) * 0.36, 0.5 + math.sin(ang - 0.12) * 0.36)
        right = (0.5 + math.cos(ang + 0.12) * 0.36, 0.5 + math.sin(ang + 0.12) * 0.36)
        chev = np.maximum(chev, poly_mask(S, [tip, left, (0.5 + math.cos(ang) * 0.34, 0.5 + math.sin(ang) * 0.34), right]))
    v = np.maximum(v, chev * 0.9)
    return v + blur(v, 5) * 0.35


def swirl_plane():
    r, a = polar()
    v = np.zeros_like(r)
    for k in range(3):
        ph = (a + k * 2 * math.pi / 3 - r * 9) % (2 * math.pi)
        arm = np.clip(1 - ph / 1.6, 0, 1) * band(r, 0.3, 0.26, 0.04)
        v = np.maximum(v, arm)
    v = np.maximum(v, band(r, 0.45, 0.012) * 0.6)
    return v + blur(v, 4) * 0.3


def star_plane():
    r, a = polar()
    pts = []
    for i in range(16):
        ang = i * math.pi / 8 - math.pi / 2
        rr = (0.46 if i % 4 == 0 else 0.3) if i % 2 == 0 else 0.12
        pts.append((0.5 + math.cos(ang) * rr, 0.5 + math.sin(ang) * rr))
    star = poly_mask(S, pts)
    edge = np.clip(star - poly_mask(S, [(0.5 + (x - 0.5) * 0.85, 0.5 + (y - 0.5) * 0.85) for x, y in pts]), 0, 1)
    v = np.maximum(edge * 0.95, star * 0.25)
    v = np.maximum(v, band(r, 0.06, 0.02) * 0.9)
    return v + blur(v, 4) * 0.3


def sun_plane():
    r, a = polar()
    rays = np.clip(np.cos(a * 12) * 3 - 1.6, 0, 1) * band(r, 0.36, 0.14, 0.02)
    v = np.maximum(band(r, 0.2, 0.03) * 0.95, rays * 0.9)
    v = np.maximum(v, band(r, 0.45, 0.014) * 0.7)
    wing = np.zeros_like(r)
    for s in (-1, 1):
        for k in range(3):
            y0 = 0.5 + (k - 1) * 0.05
            wing = np.maximum(wing, poly_mask(S, [(0.5 + s * 0.23, y0 - 0.012), (0.5 + s * (0.42 - k * 0.04), y0 - 0.04 + k * 0.03),
                                                  (0.5 + s * 0.23, y0 + 0.012)]))
    v = np.maximum(v, wing * 0.8)
    return v + blur(v, 5) * 0.3


def crest_plane():
    r, a = polar()
    v = band(r, 0.44, 0.03) * 0.9
    horns = np.zeros_like(r)
    for s in (-1, 1):
        horns = np.maximum(horns, poly_mask(S, [(0.5 + s * 0.08, 0.5), (0.5 + s * 0.3, 0.3), (0.5 + s * 0.26, 0.14), (0.5 + s * 0.2, 0.3),
                                                (0.5 + s * 0.04, 0.42)]))
    shield = poly_mask(S, [(0.36, 0.44), (0.64, 0.44), (0.62, 0.66), (0.5, 0.78), (0.38, 0.66)])
    inner = poly_mask(S, [(0.4, 0.47), (0.6, 0.47), (0.585, 0.64), (0.5, 0.74), (0.415, 0.64)])
    v = np.maximum(v, horns * 0.85)
    v = np.maximum(v, np.clip(shield - inner, 0, 1) * 0.95)
    v = np.maximum(v, inner * 0.25)
    return v + blur(v, 5) * 0.3


PLANES = [ring_plane, swirl_plane, star_plane, sun_plane, crest_plane]


def build(out, save_png, preview):
    out.mkdir(parents=True, exist_ok=True)
    imgs = []
    for i, fn in enumerate(PLANES):
        v = np.clip(fn(), 0, 1)
        g = (v * 255 + 0.5).astype(np.uint8)
        img = Image.fromarray(np.dstack([g, g, g]), "RGB")
        save_png(img, out / f"target_symbol_plane_{i}.png")
        imgs.append(img.convert("RGBA"))
    print(f"target: {len(PLANES)} planes")
    if preview:
        grid_sheet(imgs, preview / "target.png", cols=5)
