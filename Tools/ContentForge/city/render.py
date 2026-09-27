"""Off-screen Godot renders of the city (never the game client): street views, an aerial and building tests.

  python Tools/ContentForge/city/render.py [--out <dir>] [--light noon] [--test]

Uses the cached kit project from `renders/kitproject.py` and `renders/godot/render.gd`.
"""
import argparse
import json
import math
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

from renders import kitproject  # noqa: E402
from renders.lights import LIGHTS  # noqa: E402
from renders.render import GODOT, Heights  # noqa: E402

REPO = HERE.parents[2]
CLIENT = REPO / "Client"
STEM = "zone_021"
CITY_JSON = CLIENT / "assets" / "terrain" / STEM / "city.json"
EYE_HEIGHT = 1.7


def shot(out, eye, target, light="noon", size=(1600, 900), fov=60.0, shadow=180.0):
    return {"out": str(out).replace("\\", "/"), "size": list(size), "light": LIGHTS[light], "eye": list(eye),
            "target": list(target), "fov": fov, "ortho": False, "extent": 0, "shadow_distance": shadow}


def run(shots, city=CITY_JSON, flat=None, godot=GODOT):
    project = kitproject.prepare(godot)
    with tempfile.TemporaryDirectory() as tmp:
        job = {"client": str(CLIENT).replace("\\", "/"), "stem": STEM, "city": str(city).replace("\\", "/"),
               "shots": shots}
        if flat:
            job["flat"] = flat
        path = Path(tmp) / "job.json"
        path.write_text(json.dumps(job))
        res = subprocess.run([godot, "--path", str(project), "--script", "render.gd", "--", str(path)],
                             capture_output=True, text=True)
        missing = [s["out"] for s in shots if not Path(s["out"]).exists()]
        if missing:
            sys.stderr.write(res.stdout[-3000:] + res.stderr[-3000:])
            raise SystemExit(f"godot did not render {len(missing)} shot(s)")
        for ln in res.stdout.splitlines():
            if ln.startswith("city:"):
                print(ln)


def street(hm, at, toward, light, out, up=EYE_HEIGHT, fov=62.0, look_up=2.5):
    ax, az = at
    tx, tz = toward
    eye = [ax, hm.at(ax, az) + up, az]
    target = [tx, hm.at(tx, tz) + look_up, tz]
    return shot(out, eye, target, light, fov=fov)


def aerial(hm, centre, dist, height, yaw_deg, light, out, fov=50.0):
    a = math.radians(yaw_deg)
    ex, ez = centre[0] + math.sin(a) * dist, centre[1] + math.cos(a) * dist
    eye = [ex, hm.at(ex, ez) + height, ez]
    target = [centre[0], hm.at(*centre), centre[1]]
    return shot(out, eye, target, light, fov=fov, shadow=500.0)


def city_views(out_dir, light, views):
    hm = Heights(STEM)
    shots = []
    for name, v in views.items():
        path = Path(out_dir) / f"{name}.png"
        if v["kind"] == "street":
            shots.append(street(hm, v["at"], v["toward"], v.get("light", light), path, fov=v.get("fov", 62.0),
                                up=v.get("up", EYE_HEIGHT), look_up=v.get("look_up", 2.5)))
        else:
            shots.append(aerial(hm, v["centre"], v["dist"], v["height"], v["yaw"], v.get("light", light), path,
                                fov=v.get("fov", 50.0)))
    run(shots)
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
