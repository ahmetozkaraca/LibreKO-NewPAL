"""Engine renders of the original zones: minimaps, menu backgrounds, warp images and stage previews.

Run from the repository root (Godot 4.7 opens its own small off-screen window per zone):
  python Tools/ContentForge/renders/render.py [minimaps] [backgrounds] [warps] [stage] [--zones zone_021,..]
      [--godot <console exe>] [--preview <dir>]
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image, ImageEnhance

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
CLIENT = REPO / "Client"
PROJECT = HERE / "godot"
GODOT = r"C:\Users\mustafa\Desktop\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
KEEP_IMPORT = '[remap]\n\nimporter="keep"\n'
STEPS = ["minimaps", "backgrounds", "warps", "stage", "ground"]
CELL = 4.0
ADDON = CLIENT / "addons" / "terrain_3d"
EXTENSION = "res://addons/terrain_3d/terrain.gdextension"
SUPERSAMPLE = 2
MINIMAP_PX = 2048
WARP_SIZE = (162, 186)
JPG_QUALITY = 92
WEBP_QUALITY = 88
MAP_LIGHT = {"zone_011": "map_snow"}
# The water material Client/src/Terrain/Water.cs builds; scroll pairs are (river, pond).
CLIENT_WATER = {"wave_speed": 1.8, "wave_amp": 0.17, "scroll_a": [[0.045, 0.028], [0.030, 0.018]],
                "scroll_b": [[-0.032, 0.040], [-0.022, 0.028]], "nmap_scale": 0.025, "normal_strength": 0.08,
                "absorption": 0.08, "rough_min": 0.215, "spec_amt": 0.06, "foam_depth": 0.45, "foam_amount": 0.18,
                "deep_color": [0.05, 0.16, 0.21], "shallow_color": [0.10, 0.30, 0.36],
                "foam_color": [0.92, 0.96, 0.98]}

sys.path.insert(0, str(HERE.parent))
from renders import kitproject  # noqa: E402
from renders.lights import LIGHTS  # noqa: E402
from renders.shots import BACKGROUNDS, GROUND_VIEWS, STAGE_AIM, STAGE_EYE, STAGE_PULLBACK, STAGES  # noqa: E402


def design():
    return json.loads((REPO / "Tools" / "ContentForge" / "zones" / "design.json").read_text(encoding="utf-8"))


def float_png(path):
    img = Image.open(path)
    n = img.size[0]
    return np.asarray(img).copy().view("<f4").reshape(n, n).astype(np.float64)


def terrain3d(stem):
    path = CLIENT / "assets" / "terrain" / stem / "terrain3d.json"
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else None


class Heights:
    def __init__(self, stem):
        self.h = float_png(CLIENT / "assets" / "terrain" / stem / "heightmap.png")
        self.n = self.h.shape[0]
        desc = terrain3d(stem)
        self.cell = float(desc["cellSize"]) if desc else CELL
        self.extent = (self.n - 1) * self.cell

    def at(self, x, z):
        gx = np.clip(x / self.cell, 0, self.n - 1.001)
        gz = np.clip(z / self.cell, 0, self.n - 1.001)
        i, j = int(gx), int(gz)
        fx, fz = gx - i, gz - j
        a = self.h[j, i] * (1 - fx) + self.h[j, i + 1] * fx
        b = self.h[j + 1, i] * (1 - fx) + self.h[j + 1, i + 1] * fx
        return float(a * (1 - fz) + b * fz)

    def clear_above(self, a, b, samples=64):
        top = 0.0
        for t in np.linspace(0, 1, samples):
            x, z = a[0] + (b[0] - a[0]) * t, a[2] + (b[2] - a[2]) * t
            y = a[1] + (b[1] - a[1]) * t
            top = max(top, self.at(x, z) + 2.0 - y)
        return top


def orbit(hm, target_xz, dist, height, yaw_deg, target_up=4.0, lift=True):
    tx, tz = target_xz
    ty = hm.at(tx, tz) + target_up
    a = np.radians(yaw_deg)
    ex, ez = tx + np.sin(a) * dist, tz + np.cos(a) * dist
    eye = [ex, hm.at(ex, ez) + height, ez]
    target = [tx, ty, tz]
    if lift:
        eye[1] += hm.clear_above(eye, target)
    return eye, target


def smoothstep01(t):
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3 - 2 * t)


def terrain3d_job(stem, tmp):
    """The images the client hands Terrain3D (Terrain3DLayout): heights, control and colours over the apron area,
    mirrored on x because Godot x is minus zone x."""
    desc = terrain3d(stem)
    if desc is None:
        return None
    folder = CLIENT / "assets" / "terrain" / stem
    h = float_png(folder / "heightmap.png")
    n = h.shape[0]
    cell = float(desc["cellSize"])
    extent = (n - 1) * cell
    ap = desc["apron"]
    apron = float_png(folder / ap["file"])
    a_cell, ox, oz = float(ap["cellSize"]), float(ap["originX"]), float(ap["originZ"])
    a_extent = (apron.shape[0] - 1) * a_cell
    region = int(desc["regionSize"])
    side = (int(round(a_extent / cell)) + region - 1) // region * region
    ko_max_x, ko_min_z = ox + a_extent, oz
    kx = ko_max_x - np.arange(side) * cell
    kz = ko_min_z + np.arange(side) * cell
    KX, KZ = np.meshgrid(kx, kz)
    col = np.rint(KX / cell).astype(int)
    row = np.rint(KZ / cell).astype(int)
    inside = (col >= 0) & (row >= 0) & (col < n) & (row < n)
    cc, rr = np.clip(col, 0, n - 1), np.clip(row, 0, n - 1)
    edge = h[rr, cc]
    gx = np.clip((KX - ox) / a_cell, 0, apron.shape[0] - 1.0001)
    gz = np.clip((KZ - oz) / a_cell, 0, apron.shape[0] - 1.0001)
    x0, z0 = gx.astype(int), gz.astype(int)
    fx, fz = gx - x0, gz - z0
    a = apron[z0, x0] * (1 - fx) + apron[z0, x0 + 1] * fx
    b = apron[z0 + 1, x0] * (1 - fx) + apron[z0 + 1, x0 + 1] * fx
    sample = a * (1 - fz) + b * fz
    dx = np.maximum(np.maximum(-KX, KX - extent), 0)
    dz = np.maximum(np.maximum(-KZ, KZ - extent), 0)
    t = smoothstep01(np.hypot(dx, dz) / float(ap["blend"])) if ap["blend"] > 0 else 1.0
    heights = np.where(inside, edge, edge + (sample - edge) * t).astype("<f4")
    ctrl = np.asarray(Image.open(folder / desc["control"])).copy().view("<u4").reshape(n, n)
    gz_, gx_ = np.gradient(heights.astype(np.float64), cell)
    slope = np.hypot(gx_, gz_)
    lo, hi = float(ap["slopeLow"]), float(ap["slopeHigh"])
    blend = np.rint(smoothstep01((slope - lo) / (hi - lo)) * 255).astype(np.uint32)
    outside = (np.uint32(ap["baseLayer"]) << 27) | (np.uint32(ap["steepLayer"]) << 22) | (blend << 14)
    control = np.where(inside, ctrl[rr, cc], outside).astype("<u4")
    colors = np.asarray(Image.open(folder / desc["color"]).convert("RGBA"))
    color = np.where(inside[..., None], colors[rr, cc], np.array([255, 255, 255, 128], np.uint8)).astype(np.uint8)
    out = {}
    for name, arr in (("height", heights), ("control", control), ("color", color)):
        path = tmp / f"{stem}_{name}.bin"
        path.write_bytes(np.ascontiguousarray(arr).tobytes())
        out[name] = str(path).replace("\\", "/")
    mats = json.loads((CLIENT / "assets" / "original" / "ground3d" / "materials.json").read_text(encoding="utf-8"))
    by_name = {m["name"]: m for m in mats["materials"]}
    out.update({"side": side, "cell": cell, "origin": [-ko_max_x, ko_min_z], "region": region,
                "mesh_size": desc.get("meshSize", 64), "mesh_lods": desc.get("meshLods", 7),
                "layers": [by_name[l] for l in desc["layers"]], "shader": desc.get("shader", {}),
                "water": CLIENT_WATER})
    return out


def sync_addon(project=PROJECT):
    dst = project / "addons" / "terrain_3d"
    if not dst.exists():
        shutil.copytree(ADDON, dst, ignore=shutil.ignore_patterns("*.uid"))
    (project / ".godot").mkdir(exist_ok=True)
    (project / ".godot" / "extension_list.cfg").write_text(EXTENSION + "\n", encoding="utf-8")


def run_godot(stem, shots, godot, flat=None):
    """Renders shots of a zone; a zone with a kit city (city.json) renders in the kit project, city included."""
    city = CLIENT / "assets" / "terrain" / stem / "city.json"
    project = kitproject.prepare(godot) if city.exists() else PROJECT
    with tempfile.TemporaryDirectory() as tmp:
        job = Path(tmp) / "job.json"
        t3d = None if flat else terrain3d_job(stem, Path(tmp))
        if t3d:
            sync_addon(project)
        doc = {"client": str(CLIENT).replace("\\", "/"), "stem": stem, "shots": shots, "t3d": t3d}
        if city.exists():
            doc["city"] = str(city).replace("\\", "/")
        if flat:
            doc["flat"] = flat
        job.write_text(json.dumps(doc))
        res = subprocess.run([godot, "--path", str(project), "--script", "render.gd", "--", str(job)],
                             capture_output=True, text=True)
        missing = [s["out"] for s in shots if not Path(s["out"]).exists()]
        if missing:
            sys.stderr.write(res.stdout[-4000:] + res.stderr[-4000:])
            raise SystemExit(f"godot did not render {len(missing)} shot(s) of {stem}")


def keep(path):
    Path(str(path) + ".import").write_text(KEEP_IMPORT, encoding="utf-8", newline="\n")


def shot(out, size, light, eye=None, target=None, fov=55.0, ortho=False, extent=0.0, shadow=600.0):
    return {"out": str(out).replace("\\", "/"), "size": list(size), "light": LIGHTS[light], "eye": eye,
            "target": target, "fov": fov, "ortho": ortho, "extent": extent, "shadow_distance": shadow}


def finish(src, size, grade=None):
    img = Image.open(src).convert("RGB")
    if img.size != tuple(size):
        img = img.resize(tuple(size), Image.LANCZOS)
    if grade:
        img = ImageEnhance.Contrast(img).enhance(grade.get("contrast", 1.0))
        img = vignette(img, grade.get("vignette", 0.0))
    return img


def vignette(img, amount):
    if amount <= 0:
        return img
    w, h = img.size
    y, x = np.mgrid[0:h, 0:w]
    r = np.hypot((x - w / 2) / (w / 2), (y - h / 2) / (h / 2))
    k = 1.0 - amount * np.clip(r - 0.55, 0, 1) ** 1.6
    a = np.asarray(img, dtype=np.float64) * k[..., None]
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))


def minimaps(zones, godot, tmp, preview):
    for z in zones:
        stem = z["stem"]
        hm = Heights(stem)
        raw = tmp / f"{stem}_minimap.png"
        run_godot(stem, [shot(raw, (MINIMAP_PX, MINIMAP_PX), MAP_LIGHT.get(stem, "map"), ortho=True,
                              extent=hm.extent, shadow=hm.extent * 1.5)], godot)
        img = Image.open(raw).convert("RGB")
        out = CLIENT / "assets" / "terrain" / stem / "minimap.webp"
        img.save(out, "WEBP", quality=WEBP_QUALITY, method=6)
        keep(out)
        if preview:
            img.resize((1024, 1024), Image.LANCZOS).save(preview / f"minimap_{stem}.png")
        print(f"minimap {stem}")


def by_stem(zones):
    return {z["stem"]: z for z in zones}


def backgrounds(zones, godot, tmp, preview):
    wanted = by_stem(zones)
    jobs = {}
    for b in BACKGROUNDS:
        if b["stem"] not in wanted:
            continue
        path = CLIENT / "assets" / "backgrounds" / b["file"]
        size = Image.open(path).size
        hm = Heights(b["stem"])
        eye, target = orbit(hm, b["target"], b["dist"], b["height"], b["yaw"], b.get("up", 4.0))
        render_size = (size[0] * SUPERSAMPLE, size[1] * SUPERSAMPLE)
        raw = tmp / (b["file"].replace("/", "_") + ".png")
        jobs.setdefault(b["stem"], []).append((b, path, size, raw, shot(
            raw, render_size, b["light"], eye, target, b.get("fov", 55.0), shadow=b.get("shadow", 500.0))))
    for stem, items in jobs.items():
        run_godot(stem, [s for *_, s in items], godot)
        for b, path, size, raw, _ in items:
            img = finish(raw, size, {"contrast": 1.04, "vignette": 0.35})
            if path.suffix == ".jpg":
                img.save(path, "JPEG", quality=JPG_QUALITY, optimize=True)
            else:
                img.save(path, "PNG", optimize=True)
            if preview:
                img.save(preview / ("bg_" + b["file"].replace("/", "_").rsplit(".", 1)[0] + ".png"))
            print(f"background {b['file']}")


def warp_camera(zone, stem, p, hm):
    p = np.asarray(p, float)
    to_c = np.array([hm.extent / 2, hm.extent / 2]) - p
    u = to_c / np.linalg.norm(to_c) if np.linalg.norm(to_c) > 1 else np.array([0.0, 1.0])
    if zone.get("indoor", False):
        q = p + u * 70.0
        eye = [p[0] - u[0] * 4.0, hm.at(p[0], p[1]) + 7.0, p[1] - u[1] * 4.0]
        return eye, [q[0], hm.at(q[0], q[1]) + 2.0, q[1]]
    edge = min(p[0], p[1], hm.extent - p[0], hm.extent - p[1])
    side = np.array([-u[1], u[0]])
    if edge < 300.0:
        e = p + u * 80.0 + side * 30.0
        eye = [e[0], hm.at(e[0], e[1]) + 40.0, e[1]]
        return eye, [p[0], hm.at(p[0], p[1]) + 2.0, p[1]]
    yaw = float(np.degrees(np.arctan2(-u[0], -u[1])))
    dist, height = (60.0, 30.0) if stem in ("zone_082", "zone_048") else (95.0, 55.0)
    return orbit(hm, p, dist, height, yaw + 25.0, 3.0)


def warps(zones, godot, tmp, preview):
    table = json.loads((CLIENT / "assets" / "original" / "warp" / "warps.json").read_text(encoding="utf-8"))
    stems = {e["img"] for e in table.values() if e.get("img")}
    wanted = by_stem(zones)
    out_dir = CLIENT / "assets" / "original" / "warp"
    jobs = {}
    for img_stem in sorted(stems):
        stem = "_".join(img_stem.split("_")[:2])
        arrival = img_stem[len(stem) + 1:]
        if stem not in wanted:
            continue
        z = wanted[stem]
        p = z["arrivals"].get(arrival) or z["arrivals"]["default"]
        hm = Heights(stem)
        eye, target = warp_camera(z, stem, p, hm)
        raw = tmp / f"warp_{img_stem}.png"
        light = "abyss" if stem in ("zone_032", "zone_081") else ("snow_day" if stem == "zone_011" else "golden")
        size = (WARP_SIZE[0] * 3, WARP_SIZE[1] * 3)
        jobs.setdefault(stem, []).append((img_stem, raw, shot(raw, size, light, eye, target, 50.0, shadow=300.0)))
    for stem, items in jobs.items():
        run_godot(stem, [s for *_, s in items], godot)
        for img_stem, raw, _ in items:
            img = finish(raw, WARP_SIZE, {"contrast": 1.05, "vignette": 0.25})
            out = out_dir / f"{img_stem}.png"
            img.save(out, optimize=True)
            keep(out)
            if preview:
                img.save(preview / f"warp_{img_stem}.png")
            print(f"warp {img_stem}")


def rotate(v, deg):
    a = np.radians(deg)
    c, s = np.cos(a), np.sin(a)
    return np.array([v[0] * c - v[2] * s, v[1], v[0] * s + v[2] * c])


def stage_frame(s, ground_y):
    stand = np.array([s["stand"][0], ground_y, s["stand"][1]])
    off = rotate(STAGE_EYE, s["yaw"])
    eye = stand + off + off / np.linalg.norm(off) * STAGE_PULLBACK
    return stand, eye, eye + rotate(STAGE_AIM, s["yaw"])


def stage(zones, godot, tmp, preview):
    wanted = by_stem(zones)
    for s in STAGES:
        if s["stem"] not in wanted or not preview:
            continue
        hm = Heights(s["stem"])
        _, eye, aim = stage_frame(s, hm.at(*s["stand"]))
        raw = preview / f"stage_{s['stem']}.png"
        run_godot(s["stem"], [shot(raw, (1600, 900), "noon", list(eye), list(aim), 45.0, shadow=200.0)], godot)
        print(f"stage preview {s['stem']}")


def ground(zones, godot, tmp, preview):
    wanted = by_stem(zones)
    for stem, views in GROUND_VIEWS.items():
        if stem not in wanted or not preview:
            continue
        hm = Heights(stem)
        shots = []
        for v in views:
            eye, target = orbit(hm, v["target"], v["dist"], v["height"], v["yaw"], v.get("up", 1.5))
            shots.append(shot(preview / f"ground_{stem}_{v['name']}.png", (1600, 900), v.get("light", "noon"), eye,
                              target, v.get("fov", 55.0), shadow=v.get("shadow", 300.0)))
        run_godot(stem, shots, godot)
        print(f"ground previews {stem}: {len(shots)}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("steps", nargs="*")
    ap.add_argument("--zones", default="")
    ap.add_argument("--godot", default=GODOT)
    ap.add_argument("--preview", type=Path)
    args = ap.parse_args()
    steps = args.steps or STEPS
    bad = [s for s in steps if s not in STEPS]
    if bad:
        ap.error(f"unknown step(s): {', '.join(bad)}")
    zones = design()["zones"]
    if args.zones:
        keep_stems = set(args.zones.split(","))
        zones = [z for z in zones if z["stem"] in keep_stems]
    if args.preview:
        args.preview.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        tmp = Path(tmp)
        for step in steps:
            globals()[step](zones, args.godot, tmp, args.preview)


if __name__ == "__main__":
    os.chdir(REPO)
    main()
