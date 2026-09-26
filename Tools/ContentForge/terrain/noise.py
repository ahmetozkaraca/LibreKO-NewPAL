"""Deterministic gradient and cellular noise on numpy arrays, optionally periodic."""
import numpy as np

LATTICE = 256


def _grads(seed, period):
    rng = np.random.default_rng(seed)
    a = rng.random((period, period)) * 2 * np.pi
    return np.cos(a), np.sin(a)


def _fade(t):
    return t * t * t * (t * (t * 6 - 15) + 10)


def perlin(x, y, seed, period=None):
    """Gradient noise in about [-1, 1]; x, y in lattice units. period (int) makes it tile."""
    p = LATTICE if period is None else int(period)
    gx, gy = _grads(seed, p)
    x0 = np.floor(x).astype(np.int64)
    y0 = np.floor(y).astype(np.int64)
    fx, fy = x - x0, y - y0

    def dot(ix, iy, dx, dy):
        ix %= p
        iy %= p
        return gx[iy, ix] * dx + gy[iy, ix] * dy

    n00 = dot(x0, y0, fx, fy)
    n10 = dot(x0 + 1, y0, fx - 1, fy)
    n01 = dot(x0, y0 + 1, fx, fy - 1)
    n11 = dot(x0 + 1, y0 + 1, fx - 1, fy - 1)
    u, v = _fade(fx), _fade(fy)
    a = n00 + (n10 - n00) * u
    b = n01 + (n11 - n01) * u
    return (a + (b - a) * v) * 1.41421356


def fbm(x, y, seed, octaves=5, lacunarity=2.0, gain=0.5, period=None):
    total = np.zeros(np.broadcast(x, y).shape)
    amp, norm, freq = 1.0, 0.0, 1.0
    for o in range(octaves):
        per = None if period is None else int(round(period * freq))
        total += amp * perlin(x * freq, y * freq, seed + o * 7919, per)
        norm += amp
        amp *= gain
        freq *= lacunarity
    return total / norm


def ridged(x, y, seed, octaves=5, period=None):
    total = np.zeros(np.broadcast(x, y).shape)
    amp, norm, freq = 1.0, 0.0, 1.0
    for o in range(octaves):
        per = None if period is None else int(round(period * freq))
        n = 1.0 - np.abs(perlin(x * freq, y * freq, seed + o * 7919, per))
        total += amp * n * n
        norm += amp
        amp *= 0.5
        freq *= 2.0
    return total / norm


def worley(x, y, seed, period):
    """Periodic cellular noise. Returns (f1, f2, cell_id) with distances in cell units."""
    p = int(period)
    rng = np.random.default_rng(seed)
    pts = rng.random((p, p, 2))
    ids = rng.random((p, p))
    cx = np.floor(x).astype(np.int64)
    cy = np.floor(y).astype(np.int64)
    f1 = np.full(np.shape(x), 9.0)
    f2 = np.full(np.shape(x), 9.0)
    cid = np.zeros(np.shape(x))
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            ix, iy = cx + dx, cy + dy
            jx, jy = ix % p, iy % p
            px = ix + pts[jy, jx, 0]
            py = iy + pts[jy, jx, 1]
            d = np.hypot(x - px, y - py)
            closer = d < f1
            f2 = np.where(closer, f1, np.minimum(f2, d))
            cid = np.where(closer, ids[jy, jx], cid)
            f1 = np.where(closer, d, f1)
    return f1, f2, cid
