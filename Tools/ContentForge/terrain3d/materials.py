"""Ground materials for Terrain3D zones: CC0 photographic PBR sets from ambientCG and Poly Haven.

Run from the repository root:
  python Tools/ContentForge/terrain3d/materials.py [--godot <console exe>] [--cache <dir>] [--size 1024]

Each set is downloaded once into the cache, packed the way Terrain3D samples it (albedo RGB + height A,
normal RGB (OpenGL) + roughness A), and written as BC7 DDS files with mipmaps into
Client/assets/original/ground3d/ by a short Godot run (Image.compress + save_dds). The client loads them
at run time with Image.LoadDdsFromBuffer, so they carry keep .import files.
"""
import argparse
import io
import json
import subprocess
import sys
import tempfile
import urllib.request
import zipfile
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
OUT = REPO / "Client" / "assets" / "original" / "ground3d"
PROJECT = HERE.parent / "renders" / "godot"
GODOT = r"C:\Users\mustafa\Desktop\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
KEEP_IMPORT = '[remap]\n\nimporter="keep"\n'
UA = {"User-Agent": "Mozilla/5.0 (ContentForge)"}
SOURCE_RES = "2k"
PATTERNED = {"cobble", "paving", "field"}
DETILE_ROTATION = 0.35
DETILE_SHIFT = 0.25

# name: (site, asset id, metres per texture repeat, albedo tint, mean roughness, normal depth, saturation). The
# source roughness maps are recentred on a mean that suits a terrain seen from above (some grass scans are almost
# glossy) and bright scans are desaturated so neighbouring layers sit together.
MATERIALS = {
    "grass_lush": ("acg", "Grass004", 3.0, [0.84, 0.88, 0.8], 0.86, 1.0, 0.72),
    "grass_dark": ("acg", "Grass001", 3.5, [0.92, 0.94, 0.9], 0.88, 1.0, 0.8),
    "meadow": ("ph", "leafy_grass", 2.5, [0.78, 0.84, 0.74], 0.86, 1.0, 0.85),
    "forest_floor": ("ph", "forrest_ground_01", 3.0, [0.72, 0.72, 0.68], 0.9, 1.0, 0.85),
    "dirt_path": ("ph", "forest_ground_04", 3.0, [0.84, 0.82, 0.8], 0.9, 1.0, 0.7),
    "mud": ("ph", "brown_mud_02", 3.0, [0.9, 0.9, 0.9], 0.55, 1.0, 0.85),
    "cobble": ("ph", "cobblestone_floor_001", 2.4, [0.95, 0.95, 0.95], 0.78, 1.2, 0.9),
    "paving": ("ph", "pavement_01", 3.0, [0.95, 0.95, 0.95], 0.76, 1.2, 0.85),
    "rock": ("ph", "rock_face_03", 6.0, [0.88, 0.88, 0.9], 0.85, 1.3, 0.55),
    "riverbed": ("ph", "ganges_river_pebbles", 2.5, [0.85, 0.85, 0.85], 0.62, 1.0, 0.8),
    "sand": ("ph", "gravelly_sand", 3.0, [0.9, 0.88, 0.86], 0.9, 1.0, 0.7),
    "field": ("ph", "dry_mud_field_001", 4.0, [0.82, 0.8, 0.78], 0.92, 1.0, 0.8),
}


def fetch(url, dest):
    if dest.exists() and dest.stat().st_size > 0:
        return dest.read_bytes()
    dest.parent.mkdir(parents=True, exist_ok=True)
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=120) as r:
        data = r.read()
    dest.write_bytes(data)
    return data


def source_url(site, asset):
    if site == "acg":
        return f"https://ambientcg.com/get?file={asset}_2K-JPG.zip"
    return f"https://polyhaven.com/a/{asset}"


def maps_acg(asset, cache):
    data = fetch(source_url("acg", asset), cache / f"{asset}_2K-JPG.zip")
    z = zipfile.ZipFile(io.BytesIO(data))

    def pick(suffix):
        name = next(n for n in z.namelist() if n.endswith(f"_{suffix}.jpg") or n.endswith(f"_{suffix}.png"))
        return Image.open(io.BytesIO(z.read(name)))

    return pick("Color"), pick("NormalGL"), pick("Roughness"), pick("Displacement")


def maps_ph(asset, cache):
    files = json.loads(fetch(f"https://api.polyhaven.com/files/{asset}", cache / f"{asset}.files.json"))

    def pick(key):
        entry = files[key][SOURCE_RES]
        fmt = "jpg" if "jpg" in entry else "png"
        url = entry[fmt]["url"]
        return Image.open(io.BytesIO(fetch(url, cache / Path(url).name)))

    return pick("Diffuse"), pick("nor_gl"), pick("Rough"), pick("Displacement")


def channel(img, size):
    return np.asarray(img.convert("L").resize((size, size), Image.LANCZOS), dtype=np.float64) / 255.0


def rgb(img, size):
    return np.asarray(img.convert("RGB").resize((size, size), Image.LANCZOS), dtype=np.float64) / 255.0


def pack(name, spec, cache, size, tmp):
    site, asset = spec[0], spec[1]
    color, normal, rough, disp = (maps_acg if site == "acg" else maps_ph)(asset, cache)
    albedo = rgb(color, size)
    grey = albedo.mean(axis=2, keepdims=True)
    albedo = np.clip(grey + (albedo - grey) * spec[6], 0.0, 1.0)
    height = channel(disp, size)
    lo, hi = np.percentile(height, 1), np.percentile(height, 99)
    height = np.clip((height - lo) / max(hi - lo, 1e-6), 0.0, 1.0)
    nrm = rgb(normal, size)
    rgh = channel(rough, size)
    rgh = np.clip(rgh - rgh.mean() + spec[4], 0.0, 1.0)
    a = np.dstack([albedo, height])
    n = np.dstack([nrm, rgh])
    pa, pn = tmp / f"{name}_albedo_height.png", tmp / f"{name}_normal_roughness.png"
    Image.fromarray((a * 255 + 0.5).astype(np.uint8), "RGBA").save(pa)
    Image.fromarray((n * 255 + 0.5).astype(np.uint8), "RGBA").save(pn)
    mean = [int(v) for v in (albedo.reshape(-1, 3).mean(axis=0) * 255).round()]
    return pa, pn, mean


def compress(jobs, godot):
    with tempfile.TemporaryDirectory() as tmp:
        job = Path(tmp) / "pack.json"
        job.write_text(json.dumps(jobs))
        res = subprocess.run([godot, "--headless", "--path", str(PROJECT), "--script", "pack_dds.gd", "--", str(job)],
                             capture_output=True, text=True)
        missing = [j["out"] for j in jobs if not Path(j["out"]).exists()]
        if missing:
            sys.stderr.write(res.stdout[-4000:] + res.stderr[-4000:])
            raise SystemExit(f"godot did not write {len(missing)} DDS file(s)")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--godot", default=GODOT)
    ap.add_argument("--cache", default=str(Path(tempfile.gettempdir()) / "contentforge_ground3d"))
    ap.add_argument("--size", type=int, default=1024)
    args = ap.parse_args()
    cache = Path(args.cache)
    OUT.mkdir(parents=True, exist_ok=True)
    index = []
    jobs = []
    with tempfile.TemporaryDirectory() as tmpdir:
        tmp = Path(tmpdir)
        for name, spec in MATERIALS.items():
            pa, pn, mean = pack(name, spec, cache / spec[1], args.size, tmp)
            da, dn = OUT / f"{name}_albedo_height.dds", OUT / f"{name}_normal_roughness.dds"
            jobs += [{"src": str(pa), "out": str(da), "normal": False},
                     {"src": str(pn), "out": str(dn), "normal": True}]
            index.append({"name": name, "albedo": da.name, "normal": dn.name, "metresPerRepeat": spec[2],
                          "tint": spec[3], "normalDepth": spec[5], "color": mean,
                          "detileRotation": 0.0 if name in PATTERNED else DETILE_ROTATION,
                          "detileShift": DETILE_SHIFT,
                          "source": source_url(spec[0], spec[1]), "license": "CC0-1.0"})
            print(f"{name}: {spec[0]} {spec[1]} mean {mean}")
        for j in jobs:
            if Path(j["out"]).exists():
                Path(j["out"]).unlink()
        compress(jobs, args.godot)
    for j in jobs:
        Path(j["out"] + ".import").write_text(KEEP_IMPORT, encoding="utf-8", newline="\n")
    path = OUT / "materials.json"
    path.write_text(json.dumps({"version": 1, "size": args.size, "materials": index}, indent=1) + "\n",
                    encoding="utf-8", newline="\n")
    Path(str(path) + ".import").write_text(KEEP_IMPORT, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
