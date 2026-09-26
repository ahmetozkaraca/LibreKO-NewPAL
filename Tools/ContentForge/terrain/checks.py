"""Build-time assertions: design points walkable, above water and reachable; town discs flat."""
from collections import deque

import numpy as np

from .collide import BORDER_INSET
from .geo import CELL

MAX_POINT_SLOPE = 30.0
MAX_WALK_SLOPE = 40.0
MAX_DISC_SLOPE = 5.0
POINT_CLEARANCE = 0.5


def walk_grid(hf, pl):
    ok = (hf.slope < MAX_WALK_SLOPE) & (hf.blocked < 0.5) & (hf.g.edge_dist() > BORDER_INSET)
    if hf.level is not None:
        ok &= (hf.H > hf.level + 0.2) | hf.frozen
    for s in pl.solids:
        r = max(s["hx"], s["hz"]) + CELL
        near = (np.abs(hf.X - s["c"][0]) < r) & (np.abs(hf.Z - s["c"][1]) < r)
        if not near.any():
            continue
        dx, dz = hf.X[near] - s["c"][0], hf.Z[near] - s["c"][1]
        inside = (np.abs(dx * s["ex"][0] + dz * s["ex"][1]) < s["hx"]) & \
                 (np.abs(dx * s["ez"][0] + dz * s["ez"][1]) < s["hz"])
        sub = ok[near]
        sub[inside] = False
        ok[near] = sub
    ok |= hf.on_bridge(hf.X, hf.Z)
    return ok


def flood(ok, start):
    n = ok.shape[0]
    seen = np.zeros_like(ok)
    q = deque([start])
    seen[start] = True
    while q:
        i, j = q.popleft()
        for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            a, b = i + di, j + dj
            if 0 <= a < n and 0 <= b < n and ok[a, b] and not seen[a, b]:
                seen[a, b] = True
                q.append((a, b))
    return seen


def nearest_ok(ok, p):
    i, j = int(round(p[1] / CELL)), int(round(p[0] / CELL))
    for r in range(3):
        for a in range(i - r, i + r + 1):
            for b in range(j - r, j + r + 1):
                if 0 <= a < ok.shape[0] and 0 <= b < ok.shape[1] and ok[a, b]:
                    return a, b
    return None


def run(hf, pl, coll):
    errors = []
    ok = walk_grid(hf, pl)
    start = nearest_ok(ok, hf.zone["arrivals"]["default"])
    reach = flood(ok, start) if start else np.zeros_like(ok)
    seg_a = np.array([a for a, _ in coll.segments]).reshape(-1, 2)
    seg_b = np.array([b for _, b in coll.segments]).reshape(-1, 2)
    for label, p in hf.points:
        x, z = p
        on_bridge = bool(hf.on_bridge(np.array([x]), np.array([z]))[0])
        h = float(hf.g.sample(hf.H, x, z))
        if hf.level is not None and not on_bridge and hf.is_wet(p):
            errors.append(f"{label} {p} is under water (h={h:.2f}, level={hf.level})")
        slope = float(hf.g.sample(hf.slope, x, z))
        if slope > MAX_POINT_SLOPE and not on_bridge:
            errors.append(f"{label} {p} slope {slope:.1f} deg")
        if pl.blocks_point(p, POINT_CLEARANCE):
            errors.append(f"{label} {p} is inside a solid structure")
        if float(hf.g.sample(hf.blocked, x, z)) >= 0.5:
            errors.append(f"{label} {p} is behind a cliff or cave wall")
        if len(seg_a):
            d = seg_b - seg_a
            t = np.clip(np.einsum("ij,ij->i", np.asarray(p, float) - seg_a, d) /
                        np.maximum(np.einsum("ij,ij->i", d, d), 1e-9), 0, 1)
            if np.min(np.linalg.norm(np.asarray(p, float) - (seg_a + t[:, None] * d), axis=1)) < POINT_CLEARANCE:
                errors.append(f"{label} {p} touches a collision wall")
        cell = nearest_ok(ok, p)
        if cell is None or not reach[cell]:
            errors.append(f"{label} {p} is not reachable from the default arrival")
    for f in hf.flats:
        d = hf.g.dist(f["center"])
        inside = d <= f["radiusM"]
        worst = float(hf.slope[inside].max()) if inside.any() else 0.0
        if worst >= MAX_DISC_SLOPE:
            errors.append(f"feature {f['name']} slope {worst:.2f} deg inside radius {f['radiusM']}")
    return errors, reach
