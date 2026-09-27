"""What the terrain generator takes from a city layout (`<city>_layout.json`): the city ground plane, the
street surfaces, the building and wall blockers for collision.bin, and which generated props stay.

`terrain/build.py` calls these for a zone that has a layout; everything else about the zone is unchanged.
"""
import json
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
LAYOUTS = {"zone_021": HERE / "moradon_layout.json"}
BRIDGE_FILES = {"zone_021": HERE / "moradon_bridges.json"}
BRIDGES = ("cf_bridge_stone", "cf_bridge_wood")
KEEP_PROPS = ("cf_warp_stone", "cf_portal", "cf_bridge_stone", "cf_bridge_wood")
SURFACE_EDGE = 1.2
SURFACE_FALLBACK = {"farmland": "dirt"}


def load(stem):
    path = LAYOUTS.get(stem)
    if path is None or not path.exists():
        return None
    return json.loads(path.read_text(encoding="utf-8"))


def keep(name):
    return name in KEEP_PROPS


def split_bridges(stem, items):
    """Takes the generated bridges out of the drawn placements (their deck and railing collision stays) and
    records them for the city build, which dresses them with kit pieces."""
    bridges = [it for it in items if it["name"] in BRIDGES]
    if stem in BRIDGE_FILES:
        BRIDGE_FILES[stem].write_text(json.dumps(bridges, indent=1), encoding="utf-8", newline="\n")
    return [it for it in items if it["name"] not in BRIDGES]


def polygon_sd(X, Z, poly):
    """Signed distance to a closed polygon, negative inside."""
    pts = np.asarray(poly, float)
    d = np.full(X.shape, np.inf)
    inside = np.zeros(X.shape, dtype=bool)
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        e = b - a
        t = np.clip(((X - a[0]) * e[0] + (Z - a[1]) * e[1]) / max(float(e @ e), 1e-9), 0.0, 1.0)
        d = np.minimum(d, np.hypot(X - a[0] - e[0] * t, Z - a[1] - e[1] * t))
        cross = ((a[1] > Z) != (b[1] > Z)) & (X < (b[0] - a[0]) * (Z - a[1]) / np.where(b[1] != a[1], b[1] - a[1], 1e-9) + a[0])
        inside ^= cross
    return np.where(inside, -d, d)


def plane(ground, X, Z):
    p = ground["plane"]
    return p["y"] + p["slope"][0] * (X - p["origin"][0]) + p["slope"][1] * (Z - p["origin"][1])


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def apply_ground(hf, layout):
    g = layout["ground"]
    sd = polygon_sd(hf.X, hf.Z, g["applyInside"])
    w = 1.0 - smoothstep(g["matchOutsideM"], g["matchOutsideM"] + g["blendM"], sd)
    hf.H = hf.H * (1 - w) + plane(g, hf.X, hf.Z) * w
    for pad in g["pads"]:
        sd = polygon_sd(hf.X, hf.Z, pad["polygon"])
        if pad.get("flatten"):
            w = 1.0 - smoothstep(0.0, g["padBlendM"], sd)
            hf.H = hf.H * (1 - w) + pad["y"] * w
        else:
            hf.H = np.where(sd < 0, np.minimum(hf.H, pad["y"]), hf.H)
    hf.slope = hf.g.slope_deg(hf.H)
    hf.blocked = hf.blocked_field()


def paint(painter, layout):
    for s in layout["surfaces"]:
        mat = s["surface"]
        mat = mat if mat in painter.w else SURFACE_FALLBACK.get(mat)
        if mat not in painter.w:
            continue
        sd = polygon_sd(painter.X, painter.Z, s["polygon"])
        painter.paint(mat, smoothstep(SURFACE_EDGE, -SURFACE_EDGE, sd))


def solids(layout):
    out = []
    for b in layout["blockers"]:
        p = np.asarray(b["polygon"], float)
        c = p.mean(axis=0)
        ex = (p[1] - p[0]) / np.linalg.norm(p[1] - p[0])
        ez = (p[3] - p[0]) / np.linalg.norm(p[3] - p[0])
        out.append({"c": c, "ex": ex, "ez": ez, "hx": float(np.linalg.norm(p[1] - p[0])) / 2,
                    "hz": float(np.linalg.norm(p[3] - p[0])) / 2, "y0": b["y0"], "y1": b["y1"]})
    return out
