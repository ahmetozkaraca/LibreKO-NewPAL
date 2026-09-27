"""Build every zone of zones/design.json into Client/assets/terrain/<stem>/ and the shared ground textures.

Run from the repository root:
  python Tools/ContentForge/props/build.py
  python Tools/ContentForge/terrain/build.py [--zones zone_021,zone_001] [--preview <dir>]
"""
import argparse
import json
import os
import sys
import time

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

from city import cityground  # noqa: E402
from terrain import checks, design, fxplace, ground, preview, textures, water  # noqa: E402
from terrain.collide import Collision  # noqa: E402
from terrain.heights import HeightField  # noqa: E402
from terrain.layout import Layout  # noqa: E402
from terrain.scatter import Scatter  # noqa: E402
from terrain3d import ZONES as TERRAIN3D_ZONES  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
TERRAIN = os.path.join(REPO, "Client", "assets", "terrain")
GROUND = os.path.join(REPO, "Client", "assets", "original", "ground")
KEEP_IMPORT = '[remap]\n\nimporter="keep"\n'
HEIGHT_STEP = 1.0 / 64.0


def keep_import(path):
    with open(path + ".import", "w", newline="\n") as f:
        f.write(KEEP_IMPORT)


def write_json(path, data):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, separators=(",", ":"))
    keep_import(path)


def write_png(path, rgba):
    Image.fromarray(rgba, "RGBA").save(path, optimize=True)
    keep_import(path)


def build_textures(names):
    os.makedirs(GROUND, exist_ok=True)
    colors = {}
    for name in sorted(names):
        rgba = textures.render(name)
        write_png(os.path.join(GROUND, name + ".png"), rgba)
        colors[name] = [int(v) for v in rgba[..., :3].reshape(-1, 3).mean(axis=0).round()]
    return colors


def heightmap_rgba(h):
    q = (np.round(h / HEIGHT_STEP) * HEIGHT_STEP).astype("<f4")
    return q.view(np.uint8).reshape(h.shape[0], h.shape[1], 4), q.astype(np.float64)


def build_zone(zone, colors, preview_dir):
    t0 = time.time()
    hf = HeightField(zone).build()
    city = cityground.load(zone["stem"])
    if city:
        cityground.apply_ground(hf, city)
    rgba, hf.H = heightmap_rgba(hf.H)
    hf.slope = hf.g.slope_deg(hf.H)
    lay = Layout(hf)
    if city:
        lay.city = city
        lay.pl.keep = cityground.keep
        lay.pl.solids += cityground.solids(city)
    lay.build()
    if city:
        lay.pl.items = cityground.split_bridges(zone["stem"], lay.pl.items)
    sc = Scatter(hf, lay).build()
    names, splat = ground.paint(hf, lay, sc)
    coll = Collision(hf, lay.pl).build()
    errors, reach = checks.run(hf, lay.pl, coll)

    out = os.path.join(TERRAIN, zone["stem"])
    os.makedirs(out, exist_ok=True)
    write_png(os.path.join(out, "heightmap.png"), rgba)
    write_png(os.path.join(out, "splat.png"), splat)
    write_json(os.path.join(out, "ground.json"), {"version": 1, "layers": [
        {"texture": n, "scale": textures.scale(n), "color": colors[n]} for n in names]})
    write_json(os.path.join(out, "water.json"), water.build(hf))
    write_json(os.path.join(out, "placements.json"), lay.pl.items)
    write_json(os.path.join(out, "fx_placements.json"), fxplace.build(hf, lay.pl.items))
    tris = coll.write(os.path.join(out, "collision.bin"))
    keep_import(os.path.join(out, "collision.bin"))
    if preview_dir:
        os.makedirs(preview_dir, exist_ok=True)
        preview.render(hf, names, splat, colors, lay.pl, coll, reach, os.path.join(preview_dir, zone["stem"] + ".png"))
    print(f"{zone['stem']}: {hf.g.n}x{hf.g.n} h {hf.H.min():.1f}..{hf.H.max():.1f} props {len(lay.pl.items)} "
          f"collision {tris} tris bridges {len(hf.bridges)} ({time.time() - t0:.1f}s)")
    return errors


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--zones", default="")
    ap.add_argument("--preview", default="")
    args = ap.parse_args()
    zones = design.load()["zones"]
    if args.zones:
        wanted = set(args.zones.split(","))
        zones = [z for z in zones if z["stem"] in wanted]
    colors = build_textures({n for z in design.load()["zones"] for n in ground.PALETTES[z["stem"]]})
    failures = {}
    for z in zones:
        if z["stem"] in TERRAIN3D_ZONES:
            print(f"{z['stem']}: built by terrain3d/build.py")
            continue
        errors = build_zone(z, colors, args.preview)
        if errors:
            failures[z["stem"]] = errors
    for stem, errors in failures.items():
        for e in errors:
            print(f"FAIL {stem}: {e}")
    if failures:
        sys.exit(1)


if __name__ == "__main__":
    main()
