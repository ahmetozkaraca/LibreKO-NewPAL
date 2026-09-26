"""collision.bin: structure boxes, bridge decks, zone border walls and cliff/cave walls.

Format: b"KOCL", u32 triangle count, then count * 3 vertices of three little-endian float32 (x, y, z)
in zone-local metres. Every face is written with both windings so it blocks from either side.
"""
import struct

import numpy as np

from .geo import CELL

BORDER_INSET = 6.0
BORDER_STEP = 8.0
WALL_BELOW = 3.0
WALL_ABOVE = 9.0
ISO = 0.5


class Collision:
    def __init__(self, hf, placements):
        self.hf = hf
        self.pl = placements
        self.tris = []
        self.segments = []

    def quad(self, a, b, c, d):
        self.tris += [(a, b, c), (a, c, d), (a, c, b), (a, d, c)]

    def boxes(self):
        for s in self.pl.solids:
            c, ex, ez = s["c"], s["ex"], s["ez"]
            corners = [c + ex * sx * s["hx"] + ez * sz * s["hz"] for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            lo = [(p[0], s["y0"], p[1]) for p in corners]
            hi = [(p[0], s["y1"], p[1]) for p in corners]
            for i in range(4):
                j = (i + 1) % 4
                self.quad(lo[i], lo[j], hi[j], hi[i])
            self.quad(*hi)
        for f in self.pl.floors:
            c, ex, ez = f["c"], f["ex"], f["ez"]
            q = [c + ex * sx * f["hx"] + ez * sz * f["hz"] for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            self.quad(*[(p[0], f["y"], p[1]) for p in q])

    def wall(self, p, q):
        g, h = self.hf.g, self.hf.H
        hp, hq = float(g.sample(h, p[0], p[1])), float(g.sample(h, q[0], q[1]))
        y0, y1 = min(hp, hq) - WALL_BELOW, max(hp, hq) + WALL_ABOVE
        self.quad((p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1]))
        self.segments.append((np.asarray(p, float), np.asarray(q, float)))

    def border(self):
        s = self.hf.g.size
        lo, hi = BORDER_INSET, s - BORDER_INSET
        n = max(1, int(round((hi - lo) / BORDER_STEP)))
        t = np.linspace(lo, hi, n + 1)
        for a, b in zip(t[:-1], t[1:]):
            for p, q in (((a, lo), (b, lo)), ((a, hi), (b, hi)), ((lo, a), (lo, b)), ((hi, a), (hi, b))):
                self.wall(p, q)

    def contours(self):
        B = self.hf.blocked
        v0, v1, v2, v3 = B[:-1, :-1], B[:-1, 1:], B[1:, 1:], B[1:, :-1]
        case = (v0 > ISO) * 1 + (v1 > ISO) * 2 + (v2 > ISO) * 4 + (v3 > ISO) * 8
        n = B.shape[0] - 1
        jj, ii = np.meshgrid(np.arange(n), np.arange(n))
        x0, z0 = jj * CELL, ii * CELL

        def t(a, b):
            d = b - a
            return np.clip(np.where(np.abs(d) < 1e-9, 0.5, (ISO - a) / np.where(np.abs(d) < 1e-9, 1, d)), 0, 1)

        e = [np.stack([x0 + t(v0, v1) * CELL, z0], -1), np.stack([x0 + CELL, z0 + t(v1, v2) * CELL], -1),
             np.stack([x0 + t(v3, v2) * CELL, z0 + CELL], -1), np.stack([x0, z0 + t(v0, v3) * CELL], -1)]
        table = {1: [(3, 0)], 2: [(0, 1)], 3: [(3, 1)], 4: [(1, 2)], 5: [(3, 0), (1, 2)], 6: [(0, 2)], 7: [(3, 2)],
                 8: [(2, 3)], 9: [(0, 2)], 10: [(0, 1), (2, 3)], 11: [(1, 2)], 12: [(1, 3)], 13: [(0, 1)], 14: [(3, 0)]}
        edge = self.hf.g.edge_dist()[:-1, :-1]
        for k, segs in table.items():
            sel = (case == k) & (edge > BORDER_INSET)
            for a, b in segs:
                for p, q in zip(e[a][sel], e[b][sel]):
                    self.wall(p, q)

    def build(self):
        self.boxes()
        self.border()
        self.contours()
        return self

    def write(self, path):
        arr = np.asarray(self.tris, dtype="<f4").reshape(-1, 9)
        with open(path, "wb") as f:
            f.write(b"KOCL")
            f.write(struct.pack("<I", len(arr)))
            f.write(arr.tobytes())
        return len(arr)
