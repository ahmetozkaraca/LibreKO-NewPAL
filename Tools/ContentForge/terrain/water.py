"""water.json: flat water sheets over rivers, lakes and moats; terrain above the level hides the overlap."""
import numpy as np

from .geo import densify

RIVER_TEX = "cf_river"
POND_TEX = "cf_pond"
RIVER_PAD = 14.0
LAKE_PAD = 12.0
RIVER_STEP = 16.0
MOAT_ROWS = 64


def patch(tex, cols, rows, level, verts):
    return {"tex": tex, "cols": cols, "rows": rows, "level_y": round(level, 3),
            "verts": [[round(float(v[0]), 2), round(float(v[2]) if len(v) > 2 else level, 3), round(float(v[1]), 2)]
                      for v in verts]}


def runs(mask):
    """Index ranges of consecutive True entries."""
    out, start = [], None
    for i, m in enumerate(list(mask) + [False]):
        if m and start is None:
            start = i
        elif not m and start is not None:
            out.append(np.arange(start, i))
            start = None
    return [r for r in out if len(r) >= 2]


def build(hf):
    out = []
    if hf.level is None:
        return out
    lvl = float(hf.level)
    for r in hf.rivers:
        pts = densify(np.vstack([r["pts"][::4], r["pts"][-1:]]), RIVER_STEP)
        tan = np.gradient(pts, axis=0)
        tan /= np.maximum(np.linalg.norm(tan, axis=1, keepdims=True), 1e-6)
        nrm = np.stack([-tan[:, 1], tan[:, 0]], axis=1)
        off = r["hw"] + RIVER_PAD
        in_lake = np.zeros(len(pts), dtype=bool)
        for lk in hf.lakes:
            if not lk["frozen"]:
                in_lake |= hf.g.sample(lk["sd"], pts[:, 0], pts[:, 1]) < 0.0
        for run in runs(~in_lake):
            verts = []
            for p, n in zip(pts[run], nrm[run]):
                verts += [p - n * off, p + n * off]
            out.append(patch(RIVER_TEX, 2, len(run), lvl, verts))
    for lk in hf.lakes:
        if lk["frozen"]:
            continue
        c, e = np.asarray(lk["c"], float), lk["r"] * 1.25 + LAKE_PAD
        g = np.linspace(-e, e, 3)
        out.append(patch(POND_TEX, 3, 3, lvl, [(c[0] + x, c[1] + z) for z in g for x in g]))
    for m in hf.moats:
        c = np.asarray(m["c"], float)
        a = np.linspace(0, 2 * np.pi, MOAT_ROWS + 1)
        verts = []
        for t in a:
            u = np.array([np.cos(t), np.sin(t)])
            verts += [c + u * (m["r"] - m["hw"] - 6), c + u * (m["r"] + m["hw"] + 6)]
        out.append(patch(POND_TEX, 2, len(a), lvl, verts))
    for tex, cols, rows, level, verts in hf.extra_water:
        out.append(patch(tex, cols, rows, level, verts))
    return out
