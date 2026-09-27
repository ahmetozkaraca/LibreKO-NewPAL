"""Build the Terrain3D zones (Moradon for now) into Client/assets/terrain/<stem>/.

Run from the repository root:
  python Tools/ContentForge/terrain3d/build.py [--preview <dir>]

Writes heightmap.png (1 m), control.png, color.png, apron.png and terrain3d.json for the Terrain3D renderer,
splat.png and ground.json for the classic renderer, water.json, collision.bin, and re-grounds the existing
placements.json and fx_placements.json onto the new heights. terrain/build.py skips the zones built here.
"""
import argparse
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

from city import cityground  # noqa: E402
from terrain import design, fxplace  # noqa: E402
from terrain.collide import Collision  # noqa: E402
from terrain.placing import Placements, yaw_along, yaw_facing  # noqa: E402
from terrain3d import ZONES, moradon  # noqa: E402
from terrain3d.field import densify  # noqa: E402
from terrain3d.paint import Painter, field_shapes, WOODS  # noqa: E402

REPO = HERE.parents[2]
TERRAIN = REPO / "Client" / "assets" / "terrain"
REGIONS = HERE / "out"
KEEP_IMPORT = '[remap]\n\nimporter="keep"\n'

LEGACY_LAYERS = ["grass", "meadow", "dirt", "cobble", "paving", "rock", "sand", "forest_floor", "mud"]
LEGACY_OF = {"grass_lush": "grass", "grass_dark": "grass", "meadow": "meadow", "forest_floor": "forest_floor",
             "dirt_path": "dirt", "mud": "mud", "cobble": "cobble", "paving": "paving", "rock": "rock",
             "riverbed": "sand", "sand": "sand", "field": "dirt"}

SHADER = {"blend_sharpness": 0.87, "enable_projection": True, "projection_threshold": 0.8,
          "enable_macro_variation": True, "macro_variation1": [0.82, 0.88, 0.72], "macro_variation2": [0.92, 0.88, 0.8],
          "macro_variation_slope": 0.3, "noise1_scale": 0.035, "noise2_scale": 0.08, "mipmap_bias": 1.0,
          "depth_blur": 0.0}
APRON_SLOPE = (0.3, 0.75)

BRIDGE_MODEL = "cf_bridge_stone"
WARP_EVENT_TYPE = 5
WARP_FOOTPRINT = 4.5
PORTAL_FOOTPRINT = 5.0
RIVER_PAD = 16.0
RIVER_STEP = 12.0


def keep(path):
    Path(str(path) + ".import").write_text(KEEP_IMPORT, encoding="utf-8", newline="\n")


def write_png(path, arr, mode="RGBA"):
    Image.fromarray(arr, mode).save(path, optimize=True)
    keep(path)


def write_json(path, data, indent=None):
    sep = None if indent else (",", ":")
    path.write_text(json.dumps(data, separators=sep, indent=indent) + ("\n" if indent else ""), encoding="utf-8",
                    newline="\n")
    keep(path)


def float_png(h):
    q = h.astype("<f4")
    return np.ascontiguousarray(q).view(np.uint8).reshape(h.shape[0], h.shape[1], 4)


def legacy_splat(painter):
    w = painter.w
    names = moradon.LAYERS
    lw = np.zeros((len(LEGACY_LAYERS),) + w.shape[1:], dtype=np.float32)
    for i, n in enumerate(names):
        lw[LEGACY_LAYERS.index(LEGACY_OF[n])] += w[i]
    order = np.argsort(-lw, axis=0)
    a, b = order[0], order[1]
    wa = np.take_along_axis(lw, a[None], 0)[0]
    wb = np.take_along_axis(lw, b[None], 0)[0]
    blend = np.clip(np.round(wb / np.maximum(wa + wb, 1e-6) * 255), 0, 255)
    return np.dstack([a, b, blend, np.full_like(blend, 128)]).astype(np.uint8)


def water_patches(m):
    r = m.river
    pts = densify(r["pts"][::4], RIVER_STEP)
    tan = np.gradient(pts, axis=0)
    tan /= np.maximum(np.linalg.norm(tan, axis=1, keepdims=True), 1e-6)
    nrm = np.stack([-tan[:, 1], tan[:, 0]], axis=1)
    half = np.interp(np.linspace(0, 1, len(pts)), np.linspace(0, 1, len(r["half"])), r["half"])
    verts = []
    for p, n, hw in zip(pts, nrm, half):
        off = hw + RIVER_PAD
        for q in (p - n * off, p + n * off):
            verts.append([round(float(q[0]), 2), m.level, round(float(q[1]), 2)])
    return [{"tex": "cf_river", "cols": 2, "rows": len(pts), "level_y": m.level, "verts": verts}]


class Ground:
    """The part of a terrain/heights.HeightField the placement, collision and fx helpers read."""

    def __init__(self, m):
        self.g, self.H, self.falls = m.g, m.H, []


def placements(m, ground):
    pl = Placements(ground)
    for w in design.warp_gates(m.zone):
        at = w["gate"]["at"]
        pl.add("cf_warp_stone", at[0], at[1], 0.0, event=(w["event"], WARP_EVENT_TYPE, w["belong"], 0),
               footprint=WARP_FOOTPRINT, collide=False)
    mid = m.size / 2
    for g in design.portals(m.zone):
        at = g["at"]
        pl.add("cf_portal", at[0], at[1], yaw_facing(mid - at[0], mid - at[1]), footprint=PORTAL_FOOTPRINT)
    for b in m.bridges:
        pl.add(BRIDGE_MODEL, b["c"][0], b["c"][1], yaw_along(b["u"][0], b["u"][1]), (b["span"] / 10.0, 1.0, 1.0),
               y=b["deck"], footprint=b["span"] / 2)
    if m.layout:
        pl.solids += cityground.solids(m.layout)
        pl.items = cityground.drawn(pl.items)
    return pl


def regions(m, painter):
    """Areas other generators place into: woods for trees, fields for fences, and the heights of the city pads."""
    REGIONS.mkdir(exist_ok=True)
    data = {"stem": m.zone["stem"], "cellSize": moradon.CELL, "waterLevel": m.level,
            "woods": [{"center": list(c), "radiusM": r} for c, r in WOODS],
            "fields": [{"polygon": f["poly"], "furrowDeg": f["deg"]} for f in field_shapes()],
            "bridges": [{"name": b["name"], "a": b["a"].round(2).tolist(), "b": b["b"].round(2).tolist(),
                         "deck": b["deck"], "width": b["width"]} for b in m.bridges],
            "roads": [{"points": r["pts"][::5].round(1).tolist(), "halfWidth": r["half"]} for r in m.roads],
            "cityPlateau": round(m.plateau, 2),
            "pads": [{"polygon": p["polygon"], "height": round(p["_h"], 3)} for p in m.city.get("pads", []) if "_h" in p]}
    out = REGIONS / f"{m.zone['stem']}_regions.json"
    out.write_text(json.dumps(data, indent=1) + "\n", encoding="utf-8", newline="\n")


def check(m):
    errors = []
    for p in m.must_walk():
        i, j = int(round(p[0])), int(round(p[1]))
        if m.H[j, i] < m.level + 0.3:
            errors.append(f"design point {p.tolist()} is under water")
        if m.slope[j, i] > 30.0:
            errors.append(f"design point {p.tolist()} is on a {m.slope[j, i]:.0f} degree slope")
    return errors


def build_zone(zone, preview):
    folder = TERRAIN / zone["stem"]
    folder.mkdir(parents=True, exist_ok=True)
    m = moradon.Moradon(zone).build()
    painter = Painter(m).run()
    ctrl, _, _, _ = painter.control()
    colors = painter.colors()
    ag, apron = m.apron()

    write_png(folder / "heightmap.png", float_png(m.H))
    write_png(folder / "control.png", np.ascontiguousarray(ctrl).view(np.uint8).reshape(ctrl.shape + (4,)))
    write_png(folder / "color.png", colors)
    write_png(folder / "apron.png", float_png(apron))
    write_png(folder / "splat.png", legacy_splat(painter))
    ground = folder / "ground.json"
    if not ground.exists():
        raise SystemExit(f"{ground} is missing: run terrain/build.py for the classic layer list first")
    write_json(folder / "terrain3d.json", {
        "version": 1, "cellSize": moradon.CELL, "regionSize": 512, "meshSize": 64, "meshLods": 7,
        "control": "control.png", "color": "color.png",
        "apron": {"file": "apron.png", "cellSize": moradon.APRON_CELL, "originX": -moradon.APRON_MARGIN,
                  "originZ": -moradon.APRON_MARGIN, "blend": moradon.APRON_BLEND,
                  "baseLayer": moradon.L["grass_dark"], "steepLayer": moradon.L["meadow"],
                  "slopeLow": APRON_SLOPE[0], "slopeHigh": APRON_SLOPE[1]},
        "layers": moradon.LAYERS, "shader": SHADER}, indent=1)
    write_json(folder / "water.json", water_patches(m))
    base = Ground(m)
    pl = placements(m, base)
    write_json(folder / "placements.json", pl.items)
    write_json(folder / "fx_placements.json", fxplace.build(base, pl.items))
    coll = Collision(base, pl)
    coll.boxes()
    coll.border()
    tris = coll.write(str(folder / "collision.bin"))
    keep(folder / "collision.bin")
    count = len(pl.items)
    regions(m, painter)
    errors = check(m)
    if preview:
        Path(preview).mkdir(parents=True, exist_ok=True)
        top = painter.w.argmax(axis=0)
        palette = np.array([[88, 112, 44], [62, 88, 38], [140, 128, 80], [110, 96, 60], [120, 100, 72], [80, 66, 50],
                            [120, 116, 106], [150, 140, 125], [128, 110, 90], [110, 104, 96], [170, 140, 100],
                            [100, 80, 60]], dtype=np.uint8)
        Image.fromarray(palette[top][::-1]).save(Path(preview) / f"{zone['stem']}_paint.png")
    print(f"{zone['stem']}: {m.g.n}x{m.g.n} at {moradon.CELL} m, h {m.H.min():.1f}..{m.H.max():.1f}, "
          f"plateau {m.plateau:.1f}, placements {count}, collision {tris} tris, apron {ag.n}x{ag.n}")
    return errors


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview", default="")
    args = ap.parse_args()
    failures = []
    for z in design.load()["zones"]:
        if z["stem"] in ZONES:
            failures += build_zone(z, args.preview)
    for e in failures:
        print("FAIL", e)
    if failures:
        sys.exit(1)


if __name__ == "__main__":
    main()
