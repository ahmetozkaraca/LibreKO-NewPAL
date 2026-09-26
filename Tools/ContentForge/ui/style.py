"""Shared icon look: tier colour language, backgrounds, halos and sparkles."""
import math

import numpy as np

from paint import Canvas, blur, glow, grid, rgb, smooth

R = 256

TIERS = {
    1: dict(bg="#5b4c3e", bg2="#140f0b", metal="#8e8b86", trim="#7a5f45", grip="#5c3a22", gem="#8a6d52",
            glow=None, rays=0.0, halo=0.0),
    2: dict(bg="#3f5874", bg2="#0a1119", metal="#cdd3dc", trim="#a3acb8", grip="#4d2f1d", gem="#7fa6d6",
            glow=None, rays=0.0, halo=0.0),
    3: dict(bg="#1f6a6a", bg2="#041416", metal="#9cc1e4", trim="#d4dbe2", grip="#2d3140", gem="#5fe0e8",
            glow="#59d6ff", rays=0.12, halo=0.0),
    4: dict(bg="#6a3486", bg2="#12071c", metal="#dde2e8", trim="#f0bf4c", grip="#5a1e2a", gem="#e8364a",
            glow="#ffcc66", rays=0.25, halo=0.25),
    5: dict(bg="#8a1f22", bg2="#1a0404", metal="#66707e", trim="#e0a63c", grip="#231a1a", gem="#ff5a2a",
            glow="#ff7a2a", rays=0.4, halo=0.55),
    6: dict(bg="#b8871f", bg2="#231503", metal="#f4f8ff", trim="#ffe28c", grip="#e8e0cc", gem="#8ff4ff",
            glow="#fff2b8", rays=0.75, halo=1.0),
}

RUNE = {5: "#ffb347", 6: "#b8fbff"}


def tier(t):
    return TIERS[max(1, min(6, int(t)))]


def background(t, hue=None, size=R):
    p = tier(t)
    inner = rgb(hue) if hue else rgb(p["bg"])
    outer = rgb(p["bg2"]) if not hue else rgb(hue) * 0.12
    x, y = grid(size)
    d = np.sqrt((x - 0.5) ** 2 + (y - 0.45) ** 2) / 0.72
    k = smooth(0.0, 1.0, d)[..., None]
    col = inner * (1 - k) + outer * k
    if p["rays"] > 0 and not hue:
        ang = np.arctan2(y - 0.5, x - 0.5)
        rays = (0.5 + 0.5 * np.cos(ang * 14)) ** 6
        fade = np.clip(1 - d, 0, 1) ** 1.4
        col = col + (rays * fade * p["rays"] * 0.55)[..., None] * rgb(p["glow"] or "#ffffff")
    cv = Canvas(size)
    cv.rgb = col.astype(np.float32)
    cv.a[:] = 1.0
    return cv


def halo(cv, t, mask=None, color=None, scale=1.0):
    p = tier(t)
    amount = p["halo"] * scale
    if amount <= 0:
        return
    c = rgb(color or p["glow"] or "#ffffff")
    if mask is None:
        x, y = grid(cv.size)
        d = np.sqrt((x - 0.5) ** 2 + (y - 0.5) ** 2)
        cv.add(c, np.clip(1 - d / 0.45, 0, 1) ** 2 * 0.55 * amount)
    else:
        glow(cv, mask, c, 10, 0.9 * amount)
        glow(cv, mask, c, 26, 0.6 * amount)


def sparkle(cv, cx, cy, r, color="#ffffff", strength=1.0):
    x, y = grid(cv.size)
    dx, dy = np.abs(x - cx), np.abs(y - cy)
    star = np.clip(1 - (dx / r + dy * 7 / r), 0, 1) + np.clip(1 - (dy / r + dx * 7 / r), 0, 1)
    core = np.clip(1 - np.sqrt(dx ** 2 + dy ** 2) / (r * 0.35), 0, 1)
    cv.add(rgb(color), (star * 0.9 + core) * strength)


def sparkles(cv, t, seed, count=None):
    if t < 5:
        return
    rng = np.random.default_rng(seed)
    n = count if count is not None else (3 if t == 5 else 5)
    c = tier(t)["glow"]
    for _ in range(n):
        a = rng.uniform(0, 2 * math.pi)
        rr = rng.uniform(0.28, 0.4)
        sparkle(cv, 0.5 + math.cos(a) * rr, 0.5 + math.sin(a) * rr, rng.uniform(0.035, 0.06), c, 0.9)


def shadow(cv, mask, dx=6, dy=8, sigma=6, strength=0.6):
    m = np.roll(np.roll(mask, dy, axis=0), dx, axis=1)
    cv.over(np.zeros(3, np.float32), blur(m, sigma) * strength)
