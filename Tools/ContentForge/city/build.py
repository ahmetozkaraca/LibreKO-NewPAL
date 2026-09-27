"""Build Moradon: the layout file for the terrain, the kit pieces in the client and the city placements.

Run from the repository root:
  python Tools/ContentForge/city/build.py [--kits <dir with the three MegaKit folders>] [--no-import]

Writes
  Tools/ContentForge/city/moradon_layout.json     walls, gates, street surfaces, building pads and blockers
  Client/assets/terrain/zone_021/city.json        every kit piece instance (see README.md)
  Client/assets/original/kits/<kit>/...           the glTF pieces used, their .bin files and textures
"""
import argparse
import json
import math
import random
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

from city import bridges, country, dressing, fortify, kit, nature, plan, town  # noqa: E402
from terrain.design import load as load_design, must_walk  # noqa: E402

REPO = HERE.parents[2]
STEM = "zone_021"
LAYOUT = HERE / "moradon_layout.json"
CITY_JSON = REPO / "Client" / "assets" / "terrain" / STEM / "city.json"
KEEP_IMPORT = '[remap]\n\nimporter="keep"\n'
LAYOUT_VERSION = 1
CITY_VERSION = 1
DECIMALS = 3


def design_zone():
    return next(z for z in load_design()["zones"] if z["stem"] == STEM)


def rounded(v):
    return round(float(v), DECIMALS)


def pack(items, lights):
    keys = sorted({it[0] for it in items})
    index = {k: i for i, k in enumerate(keys)}
    rows = []
    for key, x, y, z, yaw, scale, flags in items:
        yaw = math.remainder(yaw, 2 * math.pi)
        rows.append([index[key], rounded(x), rounded(y), rounded(z), round(yaw, 4),
                     [round(c, 3) for c in scale], int(flags)])
    rows.sort(key=lambda r: (r[0], r[1], r[3]))
    return {"version": CITY_VERSION, "pieces": keys, "items": rows,
            "lights": [[rounded(c) for c in p] for p in lights]}


def layout_doc(city, boxes):
    walls = plan.wall_polygon()
    return {
        "version": LAYOUT_VERSION,
        "zone": STEM,
        "coordinates": "zone metres: x = heightmap column * 4 (east), z = heightmap row * 4 (north), y up",
        "ground": {
            "plane": {"origin": list(plan.CENTER), "y": plan.GROUND_Y, "slope": list(plan.GROUND_SLOPE),
                      "formula": "y = plane.y + slope[0] * (x - origin[0]) + slope[1] * (z - origin[1])"},
            "applyInside": [list(p) for p in walls],
            "matchOutsideM": 8.0,
            "blendM": 40.0,
            "pads": city["pads"],
            "note": "Inside applyInside (and matchOutsideM beyond it) the ground is the plane; blend to the natural "
                    "terrain over blendM. Pads are building floors: ground inside a pad must not rise above its y; "
                    "a pad with flatten is levelled to exactly y and blended over padBlendM around it.",
            "padBlendM": 6.0,
        },
        "walls": {"polygon": [list(p) for p in walls], "thickness": plan.WALL_THICK, "height": plan.WALL_HEIGHT},
        "gates": [{"name": n, "at": list(g["at"]), "out": list(g["out"]), "passageM": fortify.GATE_PASSAGE}
                  for n, g in plan.GATES.items()],
        "surfaces": city["surfaces"],
        "buildings": city["buildings"],
        "blockers": boxes,
        "points": city["points"],
    }


def write_json(path, doc, keep=False):
    path.write_text(json.dumps(doc, separators=(",", ":")), encoding="utf-8", newline="\n")
    if keep:
        Path(str(path) + ".import").write_text(KEEP_IMPORT, encoding="utf-8", newline="\n")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--kits", type=Path, default=kit.DEFAULT_SOURCE)
    ap.add_argument("--no-import", action="store_true")
    args = ap.parse_args()
    rng = random.Random(plan.SEED)
    items, boxes = fortify.build(rng)
    city = town.build(rng)
    items += city["items"]
    boxes += city["boxes"]
    lights = list(city["lights"])
    zone = design_zone()
    points = [p for _, p in must_walk(zone)]
    extra, extra_lights = dressing.build(rng, city, points)
    items += extra
    lights += extra_lights
    ground = nature.Ground(STEM, zone["water"]["level"])
    extra, extra_lights = bridges.build(lambda x, z, yaw: dressing.lamp(x, z, yaw, ground.height(x, z)))
    items += extra
    lights += extra_lights
    farms = country.build(rng, zone)
    items += farms.items
    boxes += farms.boxes
    city["pads"] += farms.pads
    city["surfaces"] += farms.surfaces
    city["must_walk"] = points
    items += nature.build(rng, city, zone, [farms.keep_out()])
    doc = layout_doc(city, boxes)
    LAYOUT.write_text(json.dumps(doc, indent=1), encoding="utf-8", newline="\n")
    packed = pack(items, lights)
    write_json(CITY_JSON, packed, keep=True)
    if not args.no_import:
        written = kit.import_pieces(packed["pieces"], args.kits)
        removed = kit.prune(written)
        print(f"kits: {len(written)} files, {removed} stale removed")
    print(f"city: {len(packed['items'])} pieces of {len(packed['pieces'])} kinds, {len(boxes)} blockers, "
          f"{len(city['buildings'])} buildings, {len(lights)} lights")


if __name__ == "__main__":
    main()
