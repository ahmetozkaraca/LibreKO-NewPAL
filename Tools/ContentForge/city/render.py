"""Off-screen Godot renders of the city (never the game client): street views and aerials.

  python Tools/ContentForge/city/render.py --out <dir> [--only aerial,square] [--light noon]

Renders through `renders/render.py`: the zone's own ground (Terrain3D for Moradon), its water and the kit
city from city.json. Cameras are in `views.py`.
"""
import argparse
import math
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

from renders import render as zone_render  # noqa: E402
from renders.lights import LIGHTS  # noqa: E402

STEM = "zone_021"
EYE_HEIGHT = 1.7


def shot(out, eye, target, light="noon", size=(1600, 900), fov=60.0, shadow=180.0):
    return {"out": str(out).replace("\\", "/"), "size": list(size), "light": LIGHTS[light], "eye": list(eye),
            "target": list(target), "fov": fov, "ortho": False, "extent": 0, "shadow_distance": shadow}


def street(hm, at, toward, light, out, up=EYE_HEIGHT, fov=62.0, look_up=2.5):
    ax, az = at
    tx, tz = toward
    return shot(out, [ax, hm.at(ax, az) + up, az], [tx, hm.at(tx, tz) + look_up, tz], light, fov=fov)


def aerial(hm, centre, dist, height, yaw_deg, light, out, fov=50.0):
    a = math.radians(yaw_deg)
    ex, ez = centre[0] + math.sin(a) * dist, centre[1] + math.cos(a) * dist
    return shot(out, [ex, hm.at(ex, ez) + height, ez], [centre[0], hm.at(*centre), centre[1]], light, fov=fov,
                shadow=500.0)


def city_views(out_dir, light, views, godot=zone_render.GODOT):
    hm = zone_render.Heights(STEM)
    shots = []
    for name, v in views.items():
        path = Path(out_dir) / f"{name}.png"
        view_light = v.get("light", light)
        if v["kind"] == "street":
            shots.append(street(hm, v["at"], v["toward"], view_light, path, fov=v.get("fov", 62.0),
                                up=v.get("up", EYE_HEIGHT), look_up=v.get("look_up", 2.5)))
        else:
            shots.append(aerial(hm, v["centre"], v["dist"], v["height"], v["yaw"], view_light, path,
                                fov=v.get("fov", 50.0)))
    zone_render.run_godot(STEM, shots, godot)
    return [s["out"] for s in shots]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", type=Path, required=True)
    ap.add_argument("--light", default="noon")
    ap.add_argument("--only", default="")
    args = ap.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    from city.views import VIEWS
    views = VIEWS if not args.only else {k: v for k, v in VIEWS.items() if k in args.only.split(",")}
    for p in city_views(args.out, args.light, views):
        print(p)


if __name__ == "__main__":
    main()
