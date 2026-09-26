"""Procedural effect textures: masks drawn with numpy, colourised through palette ramps."""

import math

import numpy as np

PALETTES = {
    "fire": [(0.0, (0.35, 0.02, 0.0)), (0.35, (0.95, 0.25, 0.02)), (0.7, (1.0, 0.62, 0.12)), (0.9, (1.0, 0.9, 0.5)), (1.0, (1.0, 1.0, 0.92))],
    "frost": [(0.0, (0.02, 0.12, 0.45)), (0.4, (0.12, 0.5, 0.95)), (0.75, (0.5, 0.88, 1.0)), (1.0, (0.95, 1.0, 1.0))],
    "storm": [(0.0, (0.18, 0.08, 0.6)), (0.4, (0.35, 0.4, 1.0)), (0.75, (0.65, 0.85, 1.0)), (1.0, (1.0, 1.0, 1.0))],
    "venom": [(0.0, (0.02, 0.2, 0.04)), (0.4, (0.18, 0.7, 0.1)), (0.75, (0.6, 1.0, 0.25)), (1.0, (0.95, 1.0, 0.75))],
    "holy": [(0.0, (0.55, 0.28, 0.04)), (0.4, (0.95, 0.65, 0.18)), (0.75, (1.0, 0.88, 0.5)), (1.0, (1.0, 0.99, 0.9))],
    "heal": [(0.0, (0.02, 0.35, 0.22)), (0.4, (0.15, 0.8, 0.45)), (0.75, (0.6, 1.0, 0.6)), (1.0, (1.0, 1.0, 0.85))],
    "arcane": [(0.0, (0.18, 0.02, 0.4)), (0.4, (0.5, 0.15, 0.95)), (0.75, (0.8, 0.5, 1.0)), (1.0, (1.0, 0.92, 1.0))],
    "shadow": [(0.0, (0.02, 0.0, 0.04)), (0.5, (0.12, 0.05, 0.2)), (1.0, (0.35, 0.22, 0.45))],
    "blood": [(0.0, (0.25, 0.0, 0.02)), (0.4, (0.75, 0.04, 0.08)), (0.75, (1.0, 0.3, 0.3)), (1.0, (1.0, 0.85, 0.85))],
    "steel": [(0.0, (0.15, 0.2, 0.3)), (0.4, (0.45, 0.58, 0.75)), (0.75, (0.8, 0.9, 1.0)), (1.0, (1.0, 1.0, 1.0))],
    "ember": [(0.0, (0.3, 0.0, 0.02)), (0.4, (0.85, 0.12, 0.04)), (0.7, (1.0, 0.45, 0.1)), (1.0, (1.0, 0.9, 0.6))],
    "gold": [(0.0, (0.45, 0.22, 0.02)), (0.4, (0.95, 0.62, 0.1)), (0.75, (1.0, 0.86, 0.35)), (1.0, (1.0, 1.0, 0.85))],
    "earth": [(0.0, (0.25, 0.12, 0.04)), (0.4, (0.62, 0.4, 0.16)), (0.75, (0.92, 0.72, 0.4)), (1.0, (1.0, 0.95, 0.8))],
    "wind": [(0.0, (0.02, 0.3, 0.32)), (0.4, (0.15, 0.75, 0.7)), (0.75, (0.6, 1.0, 0.92)), (1.0, (1.0, 1.0, 1.0))],
    "curse": [(0.0, (0.2, 0.0, 0.15)), (0.4, (0.6, 0.05, 0.45)), (0.75, (0.95, 0.35, 0.75)), (1.0, (1.0, 0.85, 0.95))],
    "azure": [(0.0, (0.02, 0.1, 0.4)), (0.4, (0.1, 0.4, 1.0)), (0.75, (0.55, 0.78, 1.0)), (1.0, (0.95, 0.98, 1.0))],
    "white": [(0.0, (0.3, 0.3, 0.32)), (0.5, (0.75, 0.75, 0.78)), (1.0, (1.0, 1.0, 1.0))],
    "ash": [(0.0, (0.08, 0.07, 0.07)), (0.5, (0.32, 0.3, 0.3)), (1.0, (0.62, 0.6, 0.58))],
    "prism": [(0.0, (0.5, 0.1, 0.7)), (0.25, (0.2, 0.4, 1.0)), (0.5, (0.2, 1.0, 0.7)), (0.75, (1.0, 0.9, 0.3)), (1.0, (1.0, 1.0, 1.0))],
}


def grid(n):
    c = (np.arange(n, dtype=np.float32) + 0.5) / n * 2.0 - 1.0
    x, y = np.meshgrid(c, c)
    return x, -y


def polar(n):
    x, y = grid(n)
    return x, y, np.sqrt(x * x + y * y), np.arctan2(y, x)


def smooth(e0, e1, v):
    t = np.clip((v - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def value_noise(n, cells, rng):
    lattice = rng.random((cells, cells)).astype(np.float32)
    c = np.arange(n, dtype=np.float32) / n * cells
    i0 = np.floor(c).astype(int)
    f = c - i0
    f = f * f * (3.0 - 2.0 * f)
    i1 = (i0 + 1) % cells
    i0 = i0 % cells
    fx, fy = np.meshgrid(f, f)
    a = lattice[np.ix_(i0, i0)]
    b = lattice[np.ix_(i0, i1)]
    c2 = lattice[np.ix_(i1, i0)]
    d = lattice[np.ix_(i1, i1)]
    top = a + (b - a) * fx
    bottom = c2 + (d - c2) * fx
    return top + (bottom - top) * fy


def fbm(n, rng, base=4, octaves=5, gain=0.5):
    total = np.zeros((n, n), np.float32)
    amp, norm, cells = 1.0, 0.0, base
    for _ in range(octaves):
        total += value_noise(n, cells, rng) * amp
        norm += amp
        amp *= gain
        cells *= 2
    return total / norm


def seg_distance(x, y, ax, ay, bx, by):
    px, py = x - ax, y - ay
    dx, dy = bx - ax, by - ay
    t = np.clip((px * dx + py * dy) / max(dx * dx + dy * dy, 1e-9), 0.0, 1.0)
    ex, ey = px - dx * t, py - dy * t
    return np.sqrt(ex * ex + ey * ey)


def strokes(n, segments, width, glow=0.0):
    x, y = grid(n)
    d = np.full((n, n), 10.0, np.float32)
    for ax, ay, bx, by in segments:
        d = np.minimum(d, seg_distance(x, y, ax, ay, bx, by))
    px = 2.0 / n
    core = 1.0 - smooth(width - px, width + px, d)
    if glow > 0.0:
        core = np.maximum(core, np.exp(-d / glow) * 0.55)
    return core


def circle_line(r, width, n, rr):
    px = 2.0 / n
    return 1.0 - smooth(width - px, width + px, np.abs(rr - r))


def polygon(cx, cy, radius, sides, rotation=0.0, step=1):
    pts = [(cx + radius * math.cos(rotation + 2 * math.pi * i / sides), cy + radius * math.sin(rotation + 2 * math.pi * i / sides)) for i in range(sides)]
    segs = []
    for i in range(sides):
        a = pts[i]
        b = pts[(i + step) % sides]
        segs.append((a[0], a[1], b[0], b[1]))
    return segs


def colorize(mask, palette, alpha_gamma=1.0, hot=1.0):
    stops = PALETTES[palette]
    m = np.clip(mask * hot, 0.0, 1.0)
    rgb = np.zeros(mask.shape + (3,), np.float32)
    ts = [s[0] for s in stops]
    for ch in range(3):
        rgb[..., ch] = np.interp(m, ts, [s[1][ch] for s in stops])
    alpha = np.clip(mask, 0.0, 1.0) ** alpha_gamma
    return np.dstack([rgb, alpha])


def white(mask):
    m = np.clip(mask, 0.0, 1.0)
    return np.dstack([np.ones_like(m), np.ones_like(m), np.ones_like(m), m])


def glow(n):
    _, _, r, _ = polar(n)
    core = np.exp(-(r / 0.16) ** 2)
    halo = np.exp(-r / 0.28) * 0.6
    return np.clip((core + halo) * (1.0 - smooth(0.85, 1.0, r)), 0, 1)


def orb(n):
    _, _, r, _ = polar(n)
    core = 1.0 - smooth(0.18, 0.34, r)
    halo = np.exp(-((r - 0.1) / 0.3) ** 2) * 0.55
    return np.clip(core + halo * (1.0 - smooth(0.8, 1.0, r)), 0, 1)


def flare(n, rays, seed):
    rng = np.random.default_rng(seed)
    _, _, r, th = polar(n)
    lengths = 0.45 + rng.random(rays) * 0.5
    widths = 0.015 + rng.random(rays) * 0.02
    out = np.exp(-(r / 0.1) ** 2)
    for i in range(rays):
        ang = 2 * math.pi * i / rays + rng.random() * 0.25
        d = np.abs(np.angle(np.exp(1j * (th - ang))))
        ray = np.exp(-(d * r / widths[i]) ** 2) * np.clip(1.0 - r / lengths[i], 0, 1) ** 1.5
        out = np.maximum(out, ray)
    out += np.exp(-r / 0.22) * 0.35
    return np.clip(out * (1.0 - smooth(0.9, 1.0, r)), 0, 1)


def spark(n):
    x, y, r, _ = polar(n)
    core = np.exp(-(r / 0.07) ** 2)
    arms = np.exp(-(np.abs(x) / 0.025) ** 2) * np.clip(1 - np.abs(y), 0, 1) ** 3
    arms = np.maximum(arms, np.exp(-(np.abs(y) / 0.025) ** 2) * np.clip(1 - np.abs(x), 0, 1) ** 3)
    return np.clip(core + arms + np.exp(-r / 0.15) * 0.3, 0, 1)


def mote(n):
    x, y, r, _ = polar(n)
    diamond = np.abs(x) + np.abs(y)
    body = 1.0 - smooth(0.12, 0.5, diamond)
    return np.clip(body ** 2 + np.exp(-(r / 0.08) ** 2) + spark(n) * 0.5, 0, 1)


def ring(n, radius=0.78, width=0.05):
    _, _, r, _ = polar(n)
    core = np.exp(-((r - radius) / width) ** 2)
    halo = np.exp(-np.abs(r - radius) / (width * 2.5)) * 0.45
    return np.clip(np.maximum(core, halo) * (1 - smooth(0.94, 1.0, r)), 0, 1)


def shock(n, seed):
    rng = np.random.default_rng(seed)
    _, _, r, th = polar(n)
    noise = fbm(n, rng, base=6, octaves=4)
    edge = smooth(0.95, 0.86, r) * smooth(0.35, 0.85, r) ** 2.2
    lip = np.exp(-((r - 0.88) / 0.035) ** 2)
    return np.clip((edge * (0.55 + 0.6 * noise) + lip) * (1.0 - smooth(0.93, 0.99, r)), 0, 1)


def runes_on_ring(n, radius, count, size, rng, rr, th):
    x, y = grid(n)
    segs = []
    for i in range(count):
        ang = 2 * math.pi * (i + 0.5) / count
        cx, cy = radius * math.cos(ang), radius * math.sin(ang)
        tx, ty = -math.sin(ang), math.cos(ang)
        nx, ny = math.cos(ang), math.sin(ang)
        pts = [(-1, -1), (0, -1), (1, -1), (-1, 0), (0, 0), (1, 0), (-1, 1), (0, 1), (1, 1)]
        for _ in range(3):
            a = pts[rng.integers(0, 9)]
            b = pts[rng.integers(0, 9)]
            if a == b:
                continue
            ax = cx + (a[0] * tx + a[1] * nx) * size
            ay = cy + (a[0] * ty + a[1] * ny) * size
            bx = cx + (b[0] * tx + b[1] * nx) * size
            by = cy + (b[0] * ty + b[1] * ny) * size
            segs.append((ax, ay, bx, by))
    return segs


def sigil(n, kind, seed):
    rng = np.random.default_rng(seed)
    x, y, r, th = polar(n)
    lw = 0.0095
    rings = [0.95, 0.9]
    segs = []
    dots = []
    extra = np.full((n, n), 10.0, np.float32)
    if kind == "arcane":
        segs += polygon(0, 0, 0.72, 6, math.pi / 2, 2)
        rings += [0.72, 0.36]
        segs += runes_on_ring(n, 0.81, 18, 0.035, rng, r, th)
        segs += polygon(0, 0, 0.36, 6, 0, 1)
        dots += [(0.72 * math.cos(math.pi / 2 + i * math.pi / 3), 0.72 * math.sin(math.pi / 2 + i * math.pi / 3)) for i in range(6)]
    elif kind == "fire":
        segs += polygon(0, 0, 0.74, 3, math.pi / 2, 1) + polygon(0, 0, 0.74, 3, -math.pi / 2, 1)
        rings += [0.5, 0.2]
        for i in range(12):
            ang = 2 * math.pi * i / 12
            segs.append((0.78 * math.cos(ang), 0.78 * math.sin(ang), 0.88 * math.cos(ang + 0.09), 0.88 * math.sin(ang + 0.09)))
        segs += runes_on_ring(n, 0.62, 9, 0.03, rng, r, th)
    elif kind == "frost":
        for i in range(6):
            ang = math.pi / 6 + 2 * math.pi * i / 6
            ca, sa = math.cos(ang), math.sin(ang)
            segs.append((0.2 * ca, 0.2 * sa, 0.8 * ca, 0.8 * sa))
            for f in (0.38, 0.58):
                bx, by = f * ca, f * sa
                for s in (-1, 1):
                    b2 = ang + s * math.pi / 4
                    segs.append((bx, by, bx + 0.15 * math.cos(b2), by + 0.15 * math.sin(b2)))
        segs += polygon(0, 0, 0.84, 6, math.pi / 6, 1)
        rings += [0.2]
    elif kind == "holy":
        for i in range(24):
            ang = 2 * math.pi * i / 24
            inner = 0.52 if i % 2 == 0 else 0.62
            segs.append((inner * math.cos(ang), inner * math.sin(ang), 0.82 * math.cos(ang), 0.82 * math.sin(ang)))
        rings += [0.46, 0.84, 0.14]
        segs += polygon(0, 0, 0.4, 8, math.pi / 8, 3)
    elif kind == "heal":
        for i in range(6):
            ang = 2 * math.pi * i / 6
            cx, cy = 0.33 * math.cos(ang), 0.33 * math.sin(ang)
            extra = np.minimum(extra, np.abs(np.sqrt((x - cx) ** 2 + (y - cy) ** 2) - 0.33))
        rings += [0.33, 0.66]
        segs += runes_on_ring(n, 0.78, 14, 0.03, rng, r, th)
    elif kind == "curse":
        for i in range(9):
            ang = 2 * math.pi * i / 9
            segs.append((0.88 * math.cos(ang), 0.88 * math.sin(ang), 0.55 * math.cos(ang + 0.18), 0.55 * math.sin(ang + 0.18)))
            segs.append((0.88 * math.cos(ang), 0.88 * math.sin(ang), 0.55 * math.cos(ang - 0.18), 0.55 * math.sin(ang - 0.18)))
        segs += polygon(0, 0, 0.5, 7, 0.3, 3)
        rings += [0.5]
        eye = np.abs(y) - 0.12 * np.clip(1 - (x / 0.26) ** 2, 0, 1) ** 0.5
        extra = np.minimum(extra, np.where(np.abs(x) < 0.26, np.abs(eye), 10.0))
        dots += [(0.0, 0.0)]
    elif kind == "war":
        for i in range(4):
            ang = math.pi / 4 + i * math.pi / 2
            ca, sa = math.cos(ang), math.sin(ang)
            tx, ty = -sa, ca
            tip = (0.86 * ca, 0.86 * sa)
            segs += [(0.4 * ca + 0.14 * tx, 0.4 * sa + 0.14 * ty, tip[0], tip[1]),
                     (0.4 * ca - 0.14 * tx, 0.4 * sa - 0.14 * ty, tip[0], tip[1]),
                     (0.4 * ca + 0.14 * tx, 0.4 * sa + 0.14 * ty, 0.4 * ca - 0.14 * tx, 0.4 * sa - 0.14 * ty)]
        rings += [0.4, 0.3]
        segs += polygon(0, 0, 0.3, 4, 0, 1)
        for i in range(32):
            ang = 2 * math.pi * i / 32
            segs.append((0.9 * math.cos(ang), 0.9 * math.sin(ang), 0.95 * math.cos(ang), 0.95 * math.sin(ang)))
    elif kind == "reticle":
        rings = [0.8, 0.45]
        for i in range(4):
            ang = i * math.pi / 2
            segs.append((0.55 * math.cos(ang), 0.55 * math.sin(ang), 0.98 * math.cos(ang), 0.98 * math.sin(ang)))
        dots += [(0.0, 0.0)]
    elif kind == "chains":
        rings = [0.45]
        for i in range(14):
            ang = 2 * math.pi * i / 14
            cx, cy = 0.72 * math.cos(ang), 0.72 * math.sin(ang)
            ca, sa = math.cos(ang + math.pi / 2), math.sin(ang + math.pi / 2)
            lx = (x - cx) * ca + (y - cy) * sa
            ly = -(x - cx) * sa + (y - cy) * ca
            ry = 0.08 if i % 2 == 0 else 0.05
            link = np.sqrt((lx / 0.17) ** 2 + (ly / ry) ** 2)
            extra = np.minimum(extra, np.abs(link - 0.8) * 0.12)
    elif kind == "shackle":
        rings = [0.8, 0.62]
        for i in range(8):
            ang = 2 * math.pi * i / 8
            segs.append((0.62 * math.cos(ang), 0.62 * math.sin(ang), 0.8 * math.cos(ang), 0.8 * math.sin(ang)))
    d = extra
    for radius in rings:
        d = np.minimum(d, np.abs(r - radius))
    if segs:
        d = np.minimum(d, seg_field(n, segs))
    for cx, cy in dots:
        d = np.minimum(d, np.maximum(np.sqrt((x - cx) ** 2 + (y - cy) ** 2) - 0.035, 0.0))
    fill = (1 - smooth(0.85, 0.95, r)) * (0.08 + 0.1 * r)
    return line_field(n, d, lw * (1.6 if kind in ("shackle", "chains") else 1.0), 0.03, fill)


def sheet(frames_list, cols, rows):
    n = frames_list[0].shape[0]
    out = np.zeros((n * rows, n * cols) + frames_list[0].shape[2:], np.float32)
    for i, f in enumerate(frames_list):
        cx, cy = i % cols, i // cols
        out[cy * n:(cy + 1) * n, cx * n:(cx + 1) * n] = f
    return out


def flame_frames(n, count, seed):
    rng = np.random.default_rng(seed)
    x, y = grid(n)
    noise_a = fbm(n, rng, base=3, octaves=5)
    noise_b = fbm(n, rng, base=6, octaves=4)
    frames = []
    for i in range(count):
        shift = int(i / count * n)
        na = np.roll(noise_a, shift, axis=0)
        nb = np.roll(noise_b, 2 * shift, axis=0)
        h = (y + 1.0) / 2.0
        sway = (na - 0.5) * 0.55 * h ** 1.2
        width = 0.46 * (1.0 - h) ** 0.9 * (0.75 + 0.5 * nb) + 0.02
        body = 1.0 - smooth(width * 0.3, width, np.abs(x - sway))
        top = 1.0 - smooth(0.45, 0.95, h + (nb - 0.5) * 0.4)
        base = smooth(0.0, 0.12, h)
        heat = body * top * base * (0.55 + 0.6 * na)
        core = (1.0 - smooth(width * 0.1, width * 0.55, np.abs(x - sway * 0.6))) * (1 - smooth(0.1, 0.55, h)) * base
        frames.append(np.clip(heat * 0.85 + core * 0.5, 0, 1))
    return frames


def burst_frames(n, count, seed):
    rng = np.random.default_rng(seed)
    _, _, r, th = polar(n)
    noise = fbm(n, rng, base=5, octaves=5)
    fine = fbm(n, rng, base=12, octaves=3)
    frames = []
    for i in range(count):
        t = (i + 0.5) / count
        radius = 0.3 + 0.62 * (1 - (1 - t) ** 2.2)
        edge = radius + (noise - 0.5) * 0.35 * (0.4 + t)
        billow = 1 - smooth(edge - 0.18, edge + 0.02, r)
        hollow = smooth(radius * t * 0.8 - 0.25, radius * t * 0.8 + 0.1, r + (fine - 0.5) * 0.2)
        body = billow * (0.4 + 0.75 * noise) * (0.35 + 0.65 * hollow)
        heat = body * (1.2 - t * 0.95)
        core = np.exp(-(r / (0.34 * (1 - t) + 0.03)) ** 2) * (1 - t) ** 1.3 * 1.4
        frames.append(np.clip((heat + core) * (1 - smooth(0.9, 1.0, r)), 0, 1))
    return frames


def smoke(n, seed):
    rng = np.random.default_rng(seed)
    _, _, r, _ = polar(n)
    noise = fbm(n, rng, base=4, octaves=5)
    blob = 1 - smooth(0.25, 0.95, r + (noise - 0.5) * 0.5)
    return np.clip(blob * (0.5 + 0.6 * noise), 0, 1)


def smoke_frames(n, count, seed):
    rng = np.random.default_rng(seed)
    _, _, r, th = polar(n)
    noise = fbm(n, rng, base=4, octaves=5)
    frames = []
    for i in range(count):
        t = i / (count - 1)
        rad = 0.35 + 0.55 * t
        blob = 1 - smooth(rad * 0.4, rad, r + (noise - 0.5) * 0.45)
        frames.append(np.clip(blob * (0.6 + 0.6 * noise) * (1 - t * 0.85), 0, 1))
    return frames


def shard(n):
    x, y = grid(n)
    body = np.abs(x) / 0.22 + np.abs(y) / 0.95
    mask = 1 - smooth(0.92, 1.0, body)
    facet = np.where(x > 0, 1.0, 0.62) * (1 - np.abs(y) * 0.4)
    ridge = np.exp(-(np.abs(x) / 0.02) ** 2) * 0.5
    edge = (1 - smooth(0.8, 0.95, body)) * 0.0 + smooth(0.8, 0.97, body) * 0.6
    return np.clip(mask * (facet * 0.75 + ridge + edge), 0, 1)


def snowflake(n):
    segs = []
    for i in range(6):
        ang = 2 * math.pi * i / 6
        ca, sa = math.cos(ang), math.sin(ang)
        segs.append((0, 0, 0.85 * ca, 0.85 * sa))
        for f, l in ((0.4, 0.25), (0.62, 0.18)):
            bx, by = f * ca, f * sa
            for s in (-1, 1):
                b2 = ang + s * math.pi / 3
                segs.append((bx, by, bx + l * math.cos(b2), by + l * math.sin(b2)))
    return strokes(n, segs, 0.035, glow=0.08)


def bolt_frames(n, count, seed):
    rng = np.random.default_rng(seed)
    frames = []
    for _ in range(count):
        pts = [(0.0, 0.97), (0.0, -0.97)]
        for depth in range(6):
            nxt = [pts[0]]
            for a, b in zip(pts, pts[1:]):
                mx, my = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
                off = (rng.random() - 0.5) * 0.55 / (1.6 ** depth)
                nxt += [(mx + off, my), b]
            pts = nxt
        segs = [(a[0], a[1], b[0], b[1]) for a, b in zip(pts, pts[1:])]
        branch = []
        for _ in range(4):
            k = rng.integers(8, len(pts) - 8)
            ax, ay = pts[k]
            ang = -math.pi / 2 + (rng.random() - 0.5) * 1.8
            length = 0.2 + rng.random() * 0.35
            bx, by = ax, ay
            for _ in range(6):
                nx = bx + math.cos(ang) * length / 6 + (rng.random() - 0.5) * 0.07
                ny = by + math.sin(ang) * length / 6
                branch.append((bx, by, nx, ny))
                bx, by = nx, ny
        main = line_field(n, seg_field(n, segs), 0.022, 0.05)
        side = line_field(n, seg_field(n, branch), 0.011, 0.03) * 0.75
        frames.append(np.clip(np.maximum(main, side), 0, 1))
    return frames


def slash(n, kind):
    x, y, r, th = polar(n)

    def arc(rot, radius, width, span, cx=0.0, cy=-0.25):
        ca, sa = math.cos(rot), math.sin(rot)
        lx = x * ca + y * sa
        ly = -x * sa + y * ca
        rr = np.sqrt((lx - cx) ** 2 + (ly - cy) ** 2)
        ang = np.arctan2(ly - cy, lx - cx) - math.pi / 2
        ang = np.angle(np.exp(1j * ang))
        along = np.clip(1 - np.abs(ang) / span, 0, 1)
        lead = np.clip((ang / span + 1) / 2, 0, 1)
        taper = along ** 0.7
        w = width * taper + 0.003
        body = np.exp(-(np.clip(radius - rr, 0, None) / w) ** 2) * (rr < radius + 0.02) * taper
        edge = np.exp(-((rr - radius) / 0.014) ** 2) * taper
        tail = np.exp(-(np.clip(radius - rr, 0, None) / (w * 2.2)) ** 2) * taper * 0.35 * (rr < radius + 0.01)
        return np.clip(body * (0.35 + 0.65 * lead) + edge + tail, 0, 1)

    if kind == "slash":
        m = arc(0.6, 1.3, 0.3, 0.62, 0.0, -1.3)
    elif kind == "cross":
        m = np.maximum(arc(0.78, 1.3, 0.24, 0.6, 0.0, -1.3), arc(-0.78, 1.3, 0.24, 0.6, 0.0, -1.3))
    elif kind == "claw":
        m = np.zeros_like(r)
        for off in (-0.2, 0.0, 0.2):
            m = np.maximum(m, arc(0.5, 1.3 + off, 0.1, 0.55, 0.0, -1.3))
    else:
        lx = x * 0.7 - y * 0.7
        ly = x * 0.7 + y * 0.7
        along = np.clip(1 - np.abs(ly) / 0.95, 0, 1)
        m = np.exp(-(lx / (0.07 * along + 0.003)) ** 2) * along ** 0.5
        m = np.maximum(m, np.exp(-(lx / (0.018 * along + 0.002)) ** 2) * along)
    return np.clip(m, 0, 1)


def impact(n, seed):
    rng = np.random.default_rng(seed)
    _, _, r, th = polar(n)
    out = np.exp(-(r / 0.12) ** 2)
    for i in range(9):
        ang = 2 * math.pi * i / 9 + rng.random() * 0.4
        length = 0.5 + rng.random() * 0.45
        d = np.abs(np.angle(np.exp(1j * (th - ang))))
        width = 0.22 * (1 - r / length)
        out = np.maximum(out, (d < np.maximum(width, 0) * 0.5) * np.clip(1 - r / length, 0, 1) ** 0.7)
    out = np.clip(out, 0, 1)
    return np.clip(out * 0.9 + np.exp(-r / 0.2) * 0.3, 0, 1) * (1 - smooth(0.92, 1.0, r))


def beam(n, seed):
    rng = np.random.default_rng(seed)
    x, y = grid(n)
    cols = value_noise(n, 24, rng)[0]
    streak = np.repeat(cols[None, :], n, axis=0)
    core = np.exp(-(x / 0.12) ** 2) * 1.0 + np.exp(-(x / 0.32) ** 2) * 0.55 + np.exp(-(x / 0.7) ** 2) * 0.2
    fade = smooth(-1.0, -0.75, y) * (1 - smooth(-0.1, 0.98, y)) ** 0.8
    return np.clip(core * fade * (0.75 + 0.45 * streak), 0, 1)


def streak(n):
    x, y = grid(n)
    along = (x + 1) / 2
    return np.clip(np.exp(-(y / (0.12 + 0.3 * along)) ** 2) * along ** 1.5 + np.exp(-(y / 0.05) ** 2) * along ** 3, 0, 1)


def bubble(n):
    _, _, r, _ = polar(n)
    x, y = grid(n)
    rim = np.exp(-((r - 0.78) / 0.07) ** 2)
    fill = (1 - smooth(0.7, 0.85, r)) * 0.2
    hi = np.exp(-(((x + 0.3) ** 2 + (y - 0.3) ** 2) / 0.02))
    return np.clip(rim + fill + hi, 0, 1)


def chevrons(n, up=True):
    x, y = grid(n)
    yy = y if up else -y
    out = np.zeros_like(x)
    for base in (-0.55, -0.05, 0.45):
        d = np.abs(yy - base - (0.35 - np.abs(x) * 0.7))
        band = (1 - smooth(0.05, 0.09, d)) * (np.abs(x) < 0.5)
        out = np.maximum(out, band * (0.6 + 0.4 * (base + 0.55)))
    return np.clip(out, 0, 1)


def hexgrid(n):
    c = (np.arange(n) + 0.5) / n
    u, v = np.meshgrid(c, c)
    k = math.sqrt(3.0)
    px, py = u * 4.0, v * 2.0 * k
    ax, ay = np.mod(px, 1.0) - 0.5, np.mod(py, k) - k / 2
    bx, by = np.mod(px - 0.5, 1.0) - 0.5, np.mod(py - k / 2, k) - k / 2
    use_a = ax * ax + ay * ay < bx * bx + by * by
    gx, gy = np.where(use_a, ax, bx), np.where(use_a, ay, by)
    d = np.maximum(np.abs(gx) * 0.5 + np.abs(gy) * k / 2, np.abs(gx))
    edge = np.exp(-((0.5 - d) / 0.03) ** 2)
    return np.clip(edge * 0.95 + 0.06 + 0.1 * (1 - d * 2), 0, 1)


def flow(n, seed):
    rng = np.random.default_rng(seed)
    noise = fbm(n, rng, base=4, octaves=4)
    x, y = grid(n)
    streaks = value_noise(n, 16, rng)
    streaks = np.repeat(streaks[:1, :], n, axis=0)
    lines = np.clip((streaks - 0.35) * 1.6, 0, 1) ** 1.5
    return np.clip(lines * (0.35 + 0.8 * noise) + noise * 0.2, 0, 1)


def band(n):
    x, y = grid(n)
    rng = np.random.default_rng(3)
    cols = value_noise(n, 16, rng)[0]
    streak = np.repeat(cols[None, :], n, axis=0)
    rise = (1 - smooth(-1.0, 0.9, y)) * smooth(-1.0, -0.8, y)
    return np.clip(rise * (0.55 + 0.6 * streak ** 2), 0, 1)


def vortex(n, arms, seed):
    rng = np.random.default_rng(seed)
    _, _, r, th = polar(n)
    noise = fbm(n, rng, base=6, octaves=4)
    spiral = np.cos(arms * th + r * 9.0 + noise * 2.0) * 0.5 + 0.5
    mask = spiral ** 3 * smooth(0.05, 0.3, r) * (1 - smooth(0.7, 0.98, r))
    return np.clip(mask + np.exp(-(r / 0.18) ** 2) * 0.8, 0, 1)


def sdf_poly_fill(n, pts):
    x, y = grid(n)
    inside = np.zeros((n, n), bool)
    m = len(pts)
    for i in range(m):
        ax, ay = pts[i]
        bx, by = pts[(i + 1) % m]
        cond = ((ay > y) != (by > y)) & (x < (bx - ax) * (y - ay) / (by - ay + 1e-9) + ax)
        inside ^= cond
    d = np.full((n, n), 10.0, np.float32)
    for i in range(m):
        ax, ay = pts[i]
        bx, by = pts[(i + 1) % m]
        d = np.minimum(d, seg_distance(x, y, ax, ay, bx, by))
    return np.where(inside, -d, d)


def glyph(n, kind):
    x, y, r, _ = polar(n)
    if kind == "exclaim":
        bar = sdf_poly_fill(n, [(-0.13, 0.85), (0.13, 0.85), (0.07, -0.25), (-0.07, -0.25)])
        dot = np.sqrt(x ** 2 + (y + 0.62) ** 2) - 0.14
        d = np.minimum(bar, dot)
    elif kind == "question":
        rr = np.sqrt(x ** 2 + (y - 0.42) ** 2)
        ang = np.arctan2(y - 0.42, x)
        arc = np.abs(rr - 0.33) - 0.1
        arc = np.where((ang > -math.pi * 0.55) | (ang < -math.pi * 0.95), arc, 10.0)
        stem = sdf_poly_fill(n, [(-0.1, 0.12), (0.1, 0.12), (0.08, -0.28), (-0.08, -0.28)])
        dot = np.sqrt(x ** 2 + (y + 0.62) ** 2) - 0.13
        d = np.minimum(np.minimum(arc, stem), dot)
    elif kind == "zed":
        d = sdf_poly_fill(n, [(-0.6, 0.6), (0.6, 0.6), (0.6, 0.4), (-0.25, -0.4), (0.6, -0.4), (0.6, -0.6),
                              (-0.6, -0.6), (-0.6, -0.4), (0.25, 0.4), (-0.6, 0.4)])
    elif kind == "heart":
        yy = -y * 1.1 + 0.25
        xx = x * 1.1
        d = (xx ** 2 + yy ** 2 - 0.35) ** 3 - xx ** 2 * (-yy) ** 3 * 0.9
        d = np.cbrt(d) * 0.8
    elif kind == "shield":
        d = sdf_poly_fill(n, [(-0.6, 0.7), (0.6, 0.7), (0.6, 0.1), (0.35, -0.45), (0.0, -0.8), (-0.35, -0.45), (-0.6, 0.1)])
    elif kind == "star":
        pts = []
        for i in range(10):
            ang = math.pi / 2 + i * math.pi / 5
            rad = 0.8 if i % 2 == 0 else 0.34
            pts.append((rad * math.cos(ang), rad * math.sin(ang)))
        d = sdf_poly_fill(n, pts)
    elif kind == "hush":
        ringd = np.abs(r - 0.62) - 0.08
        bar = seg_distance(x, y, -0.45, -0.45, 0.45, 0.45) - 0.08
        d = np.minimum(ringd, bar)
    elif kind == "eye":
        lens = np.maximum(np.sqrt(x ** 2 + (y + 0.55) ** 2) - 0.85, np.sqrt(x ** 2 + (y - 0.55) ** 2) - 0.85)
        outline = np.abs(lens) - 0.05
        pupil = r - 0.18
        d = np.minimum(outline, pupil)
    elif kind == "crack":
        rng = np.random.default_rng(77)
        segs = []
        for i in range(7):
            ang = 2 * math.pi * i / 7 + rng.random() * 0.4
            px, py = 0.0, 0.0
            for s in range(5):
                ang += (rng.random() - 0.5) * 0.7
                nx, ny = px + math.cos(ang) * 0.17, py + math.sin(ang) * 0.17
                segs.append((px, py, nx, ny))
                px, py = nx, ny
        m = strokes(n, segs, 0.02, glow=0.05)
        return m, (m > 0.6).astype(np.float32)
    elif kind == "drop":
        d = np.sqrt(x ** 2 + (y + 0.25) ** 2) - 0.45
        tip = sdf_poly_fill(n, [(-0.39, -0.05), (0.0, 0.85), (0.39, -0.05)])
        d = np.minimum(d, tip)
    elif kind == "petal":
        lens = np.maximum(np.sqrt((x - 0.55) ** 2 + y ** 2) - 0.75, np.sqrt((x + 0.55) ** 2 + y ** 2) - 0.75)
        d = lens
    elif kind in ("arrow", "arrowdown"):
        k = 1 if kind == "arrow" else -1
        pts = [(-0.12, -0.75), (0.12, -0.75), (0.12, 0.05), (0.42, 0.05), (0.0, 0.8), (-0.42, 0.05), (-0.12, 0.05)]
        d = sdf_poly_fill(n, [(px, py * k) for px, py in pts])
    else:
        raise ValueError(kind)
    px = 2.0 / n
    fill = 1 - smooth(-px, px, d)
    rim = np.exp(-(np.abs(d) / 0.03) ** 2)
    halo = np.exp(-np.maximum(d, 0) / 0.09) * 0.45
    return np.clip(fill * 0.85 + rim * 0.35 + halo, 0, 1), fill


def glyph_tex(n, kind, fill_palette, rim_palette):
    mask, fill = glyph(n, kind)
    x, y = grid(n)
    shade = 0.75 + 0.25 * y
    body = colorize(np.clip(0.45 + 0.5 * shade, 0, 1) * fill, fill_palette)
    halo = colorize(mask, rim_palette)
    out = halo.copy()
    out[..., :3] = halo[..., :3] * (1 - fill[..., None]) + body[..., :3] * fill[..., None]
    out[..., 3] = np.clip(mask, 0, 1)
    return out


def weapon_flow(n, frame, count, seed):
    rng = np.random.default_rng(seed)
    a = fbm(n, rng, base=4, octaves=5)
    b = fbm(n, rng, base=8, octaves=4)
    shift = int(frame / count * n)
    na = np.roll(a, shift, axis=1)
    nb = np.roll(b, -shift, axis=0)
    m = np.clip((na * 0.6 + nb * 0.6 - 0.35) * 1.8, 0, 1)
    return m ** 1.4


def scorch(n, seed):
    rng = np.random.default_rng(seed)
    _, _, r, _ = polar(n)
    noise = fbm(n, rng, base=5, octaves=5)
    return np.clip((1 - smooth(0.3, 0.95, r + (noise - 0.5) * 0.45)) * (0.4 + 0.8 * noise), 0, 1)


def frost_ground(n, seed):
    rng = np.random.default_rng(seed)
    _, _, r, th = polar(n)
    noise = fbm(n, rng, base=5, octaves=5)
    fine = fbm(n, rng, base=24, octaves=3)
    segs = []
    for i in range(18):
        ang = 2 * math.pi * i / 18 + rng.random() * 0.3
        px, py = 0.05 * math.cos(ang), 0.05 * math.sin(ang)
        for _ in range(7):
            ang += (rng.random() - 0.5) * 0.6
            nx, ny = px + math.cos(ang) * 0.12, py + math.sin(ang) * 0.12
            segs.append((px, py, nx, ny))
            px, py = nx, ny
    cracks = line_field(n, seg_field(n, segs), 0.004, 0.015) * 0.6
    base = (1 - smooth(0.35, 0.97, r + (noise - 0.5) * 0.4)) * (0.25 + 0.45 * noise + 0.2 * fine)
    return np.clip(base + cracks * (1 - smooth(0.7, 0.97, r)), 0, 1)


def mist(n, seed):
    rng = np.random.default_rng(seed)
    _, _, r, _ = polar(n)
    noise = fbm(n, rng, base=3, octaves=5)
    return np.clip((1 - smooth(0.2, 1.0, r)) * (0.3 + 0.9 * noise) ** 1.5, 0, 1)


def line_field(n, d, width, halo=0.045, fill=None):
    px = 2.0 / n
    core = 1.0 - smooth(width - px, width + px, d)
    out = np.maximum(core, np.exp(-np.maximum(d - width, 0.0) / halo) * 0.62)
    if fill is not None:
        out = np.maximum(out, fill)
    return np.clip(out, 0, 1)


def seg_field(n, segments):
    x, y = grid(n)
    d = np.full((n, n), 10.0, np.float32)
    for ax, ay, bx, by in segments:
        d = np.minimum(d, seg_distance(x, y, ax, ay, bx, by))
    return d


def to_u8(rgba):
    return (np.clip(rgba, 0, 1) * 255.0 + 0.5).astype(np.uint8)
