"""Original moon face: a lit sphere with procedural maria, craters and ray systems."""

import math

import numpy as np

import texgen as tg

SIZE = 256
DISC = 0.915


def moon(seed=2026):
    rng = np.random.default_rng(seed)
    n = SIZE
    x, y = tg.grid(n)
    x, y = x / DISC, y / DISC
    r2 = x * x + y * y
    inside = r2 < 1.0
    z = np.sqrt(np.clip(1.0 - r2, 0.0, 1.0))
    lon = np.arctan2(x, z)
    lat = np.arcsin(np.clip(y, -1.0, 1.0))

    low = tg.fbm(n, rng, base=3, octaves=4)
    maria = tg.smooth(0.52, 0.66, low)
    detail = tg.fbm(n, rng, base=16, octaves=4)
    albedo = 0.78 - 0.3 * maria + (detail - 0.5) * 0.12

    for _ in range(170):
        cx, cy = rng.uniform(-1, 1), rng.uniform(-1, 1)
        if cx * cx + cy * cy > 0.97:
            continue
        rad = 0.012 + (rng.random() ** 3.2) * 0.16
        cz = math.sqrt(max(0.0, 1.0 - cx * cx - cy * cy))
        dot = x * cx + y * cy + z * cz
        ang = np.arccos(np.clip(dot, -1.0, 1.0))
        d = ang / rad
        floor = (1.0 - tg.smooth(0.75, 1.0, d)) * 0.16
        rim = np.exp(-((d - 1.0) / 0.16) ** 2) * 0.13
        albedo = albedo - floor * inside + rim * inside
    for _ in range(3):
        cx, cy = rng.uniform(-0.7, 0.7), rng.uniform(-0.7, 0.7)
        cz = math.sqrt(max(0.0, 1.0 - cx * cx - cy * cy))
        dot = x * cx + y * cy + z * cz
        ang = np.arccos(np.clip(dot, -1.0, 1.0))
        heading = np.arctan2(y - cy, x - cx)
        rays = np.clip(np.cos(heading * rng.integers(9, 15) + rng.random() * 6.0), 0, 1) ** 8
        albedo = albedo + rays * np.exp(-ang / 0.35) * 0.12 * (ang > 0.03) + np.exp(-(ang / 0.03) ** 2) * 0.22

    limb = 0.62 + 0.38 * z ** 0.55
    shade = np.clip(albedo * limb, 0.0, 1.0)
    rgb = np.dstack([shade * 1.0, shade * 0.985, shade * 0.95])
    px = 2.0 / n / DISC
    alpha = 1.0 - tg.smooth(1.0 - px * 1.5, 1.0 + px * 0.5, np.sqrt(r2))
    return np.dstack([rgb, alpha])
