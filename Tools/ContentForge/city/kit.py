"""The Quaternius MegaKits (CC0) used by the city: source folders, piece bounds and the client import.

Only the pieces a build places are copied to `Client/assets/original/kits/<kit>/`, each glTF with its
.bin; the textures they reference go to `<kit>/textures/`. Opaque maps are stored as JPEG (quality 92),
maps whose alpha matters stay PNG, and every map is at most 2048 px. The village kit's normal maps come
from its `Normals Godot-Unity` folder (OpenGL convention, what glTF expects).
"""
import io
import json
import os
import shutil
from functools import lru_cache
from pathlib import Path

import numpy as np
from PIL import Image

from . import ownpieces

REPO = Path(__file__).resolve().parents[3]
CLIENT_KITS = REPO / "Client" / "assets" / "original" / "kits"
RES_KITS = "res://assets/original/kits"
DEFAULT_SOURCE = Path(os.environ.get(
    "LIBREKO_KITS",
    r"C:\Users\mustafa\AppData\Local\Temp\claude\c--Users-mustafa-Desktop-LibreKO-src"
    r"\5d5f8ec3-fd5c-42b5-ab82-72ae1e152f2d\scratchpad\assets_dl"))
MAX_TEXTURE = 2048
JPEG_QUALITY = 92
ALPHA_CUTOFF = 0.4

KITS = {
    "village": {
        "root": "Medieval_Village_MegaKit/Medieval Village MegaKit[Standard]",
        "gltf": "glTF",
        "normals": "Textures/Normals Godot-Unity",
        "url": "https://quaternius.itch.io/medieval-village-megakit",
    },
    "props": {
        "root": "Fantasy_Props_MegaKit",
        "gltf": "Exports/glTF",
        "normals": None,
        "url": "https://quaternius.itch.io/fantasy-props-megakit",
    },
    "nature": {
        "root": "Stylized_Nature_MegaKit",
        "gltf": "glTF",
        "normals": None,
        "url": "https://quaternius.itch.io/stylized-nature-megakit",
    },
}
LICENSE = "License_Standard.txt"
OWN = "own"
KEEP_ALPHA = {"T_VineLeaf_png", "Leaves_TwistedTree_C", "Leaves_NormalTree_C", "Flowers", "Leaves",
              "Leaf_Pine_C", "Grass"}
RECOLOR = {"Leaves_TwistedTree_C": (84, 124, 36), "Leaves_NormalTree_C": (70, 118, 34)}
GLASS = {"baseColorFactor": [0.16, 0.19, 0.22, 0.82], "metallicFactor": 0.2, "roughnessFactor": 0.12}
VARIANT_MARK = "__"
GRADES = {"T_WoodTrim_BaseColor": {"sat": 0.7, "val": 0.84, "tint": (1.0, 0.96, 0.92)},
          "T_RoundTiles_BaseColor": {"sat": 0.85, "val": 0.95, "tint": (1.0, 0.97, 0.95)}}
VARIANTS = {
    "brown": {"T_RoundTiles_BaseColor": {"sat": 0.55, "val": 0.72, "tint": (1.0, 0.86, 0.74)}},
    "slate": {"T_RoundTiles_BaseColor": {"sat": 0.1, "val": 0.62, "tint": (0.88, 0.96, 1.12)}},
    "amber": {"T_RoundTiles_BaseColor": {"sat": 0.9, "val": 1.0, "tint": (1.05, 0.92, 0.7)}},
    "cream": {"T_Plaster_BaseColor": {"sat": 1.0, "val": 1.0, "tint": (1.04, 0.97, 0.84)}},
    "ochre": {"T_Plaster_BaseColor": {"sat": 1.2, "val": 0.95, "tint": (1.06, 0.9, 0.66)}},
    "rose": {"T_Plaster_BaseColor": {"sat": 1.0, "val": 0.97, "tint": (1.05, 0.9, 0.86)}},
    "dark": {"T_WoodTrim_BaseColor": {"sat": 0.6, "val": 0.55, "tint": (1.0, 0.92, 0.88)}},
    "sand": {"T_UnevenBrick_BaseColor": {"sat": 1.0, "val": 1.02, "tint": (1.06, 0.98, 0.86)}},
}
HALF_SIZE = {"Bark_DeadTree", "Bark_DeadTree_Normal", "Bark_TwistedTree", "Bark_TwistedTree_Normal",
             "Rocks_Desert_Diffuse", "T_Page_Noise"}


def source_dir(kit, source=DEFAULT_SOURCE):
    k = KITS[kit]
    return Path(source) / k["root"]


def gltf_path(kit, piece, source=DEFAULT_SOURCE):
    return source_dir(kit, source) / KITS[kit]["gltf"] / f"{piece.split(VARIANT_MARK)[0]}.gltf"


def split(key):
    kit, piece = key.split("/", 1)
    return kit, piece


def variant_tokens(key):
    parts = key.split(VARIANT_MARK)
    return parts[1].split("+") if len(parts) > 1 else []


@lru_cache(maxsize=None)
def textures_of(key, source=DEFAULT_SOURCE):
    kit, piece = split(key)
    d = json.loads(gltf_path(kit, piece, source).read_text(encoding="utf-8"))
    return frozenset(i["uri"].rsplit(".", 1)[0] for i in d.get("images", []))


def variant_key(key, tokens):
    """The key of `key` recoloured by the variant tokens that touch one of its textures."""
    used = sorted({t for t in tokens if t and set(VARIANTS[t]) & textures_of(key)})
    return key + VARIANT_MARK + "+".join(used) if used else key


def grade(img, g):
    rgb = np.asarray(img.convert("RGB"), dtype=np.float64)
    lum = (rgb @ np.array([0.3, 0.59, 0.11]))[..., None]
    rgb = (lum + (rgb - lum) * g["sat"]) * g["val"] * np.array(g["tint"], float)
    return Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB")


def res_path(key):
    kit, piece = split(key)
    return f"{RES_KITS}/{kit}/{piece}.gltf"


def _node_matrix(n):
    if "matrix" in n:
        return np.array(n["matrix"], float).reshape(4, 4).T
    t = n.get("translation", [0, 0, 0])
    x, y, z, w = n.get("rotation", [0, 0, 0, 1])
    s = n.get("scale", [1, 1, 1])
    r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                  [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                  [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    m = np.eye(4)
    m[:3, :3] = r * np.array(s, float)
    m[:3, 3] = t
    return m


@lru_cache(maxsize=None)
def bounds(key, source=DEFAULT_SOURCE):
    """Axis-aligned bounds (lo, hi) of a piece in its own metres, from the glTF accessor min/max."""
    kit, piece = split(key)
    d = json.loads(gltf_path(kit, piece, source).read_text(encoding="utf-8"))
    lo, hi = np.full(3, np.inf), np.full(3, -np.inf)

    def walk(i, parent):
        nonlocal lo, hi
        n = d["nodes"][i]
        m = parent @ _node_matrix(n)
        if "mesh" in n:
            for p in d["meshes"][n["mesh"]]["primitives"]:
                a = d["accessors"][p["attributes"]["POSITION"]]
                mn, mx = np.array(a["min"], float), np.array(a["max"], float)
                for c in range(8):
                    v = np.array([mx[0] if c & 1 else mn[0], mx[1] if c & 2 else mn[1], mx[2] if c & 4 else mn[2], 1])
                    w = (m @ v)[:3]
                    lo, hi = np.minimum(lo, w), np.maximum(hi, w)
        for ch in n.get("children", []):
            walk(ch, m)

    for i in d["scenes"][d.get("scene", 0)]["nodes"]:
        walk(i, np.eye(4))
    return lo, hi


def _texture_bytes(src, name, token=None):
    img = Image.open(src)
    img.load()
    if name in GRADES:
        img = grade(img, GRADES[name])
    if token:
        img = grade(img, VARIANTS[token][name])
    if max(img.size) > MAX_TEXTURE or name in HALF_SIZE:
        side = min(MAX_TEXTURE, max(img.size)) // (2 if name in HALF_SIZE else 1)
        img = img.resize((side, side), Image.LANCZOS)
    if name in RECOLOR:
        rgba = np.asarray(img.convert("RGBA"), dtype=np.float64)
        lum = rgba[..., :3].max(axis=2, keepdims=True)
        lum = lum / max(1.0, float(np.percentile(lum[rgba[..., 3] > 128], 75)))
        rgba[..., :3] = np.clip(lum * np.array(RECOLOR[name], float), 0, 255)
        img = Image.fromarray(rgba.astype(np.uint8), "RGBA")
    buf = io.BytesIO()
    if name in KEEP_ALPHA:
        img.convert("RGBA").save(buf, "PNG", optimize=True)
        return buf.getvalue(), "png", "image/png"
    img.convert("RGB").save(buf, "JPEG", quality=JPEG_QUALITY, optimize=True, subsampling=0)
    return buf.getvalue(), "jpg", "image/jpeg"


def _texture_source(kit, uri, source):
    k = KITS[kit]
    base = source_dir(kit, source)
    if k["normals"] and uri.endswith("_Normal.png"):
        alt = base / k["normals"] / uri
        if alt.exists():
            return alt
    return base / k["gltf"] / uri


def _material_fixes(d):
    for m in d.get("materials", []):
        if m.get("name") == "MI_WindowGlass":
            m["pbrMetallicRoughness"].update(GLASS)
        if m.get("alphaMode") == "MASK":
            m["alphaCutoff"] = ALPHA_CUTOFF
            m["doubleSided"] = True


def import_pieces(keys, source=DEFAULT_SOURCE, dest=CLIENT_KITS):
    """Copies the given pieces into the client and returns the written paths relative to `dest`."""
    written = set()
    by_kit = {}
    for key in sorted(set(keys)):
        kit, piece = split(key)
        by_kit.setdefault(kit, []).append(piece)
    for kit, pieces in by_kit.items():
        out = Path(dest) / kit
        if kit == OWN:
            written |= ownpieces.write(pieces, out)
            continue
        tex_out = out / "textures"
        tex_out.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source_dir(kit, source) / LICENSE, out / LICENSE)
        written.add(f"{kit}/{LICENSE}")
        textures = {}
        for piece in pieces:
            src = gltf_path(kit, piece, source)
            tokens = variant_tokens(piece)
            d = json.loads(src.read_text(encoding="utf-8"))
            for img in d.get("images", []):
                uri = img["uri"]
                base = uri.rsplit(".", 1)[0]
                token = next((t for t in tokens if base in VARIANTS[t]), None)
                name = base + VARIANT_MARK + token if token else base
                if name not in textures:
                    data, ext, mime = _texture_bytes(_texture_source(kit, uri, source), base, token)
                    (tex_out / f"{name}.{ext}").write_bytes(data)
                    textures[name] = (ext, mime)
                    written.add(f"{kit}/textures/{name}.{ext}")
                ext, mime = textures[name]
                img["uri"] = f"textures/{name}.{ext}"
                img["mimeType"] = mime
            _material_fixes(d)
            for buf in d.get("buffers", []):
                if f"{kit}/{buf['uri']}" not in written:
                    shutil.copyfile(src.parent / buf["uri"], out / buf["uri"])
                    written.add(f"{kit}/{buf['uri']}")
            (out / f"{piece}.gltf").write_text(json.dumps(d, separators=(",", ":")), encoding="utf-8", newline="\n")
            written.add(f"{kit}/{piece}.gltf")
    return written


def prune(written, dest=CLIENT_KITS):
    """Deletes files under `dest` that the last import did not write (their .import files go too)."""
    removed = 0
    for path in Path(dest).rglob("*"):
        if not path.is_file():
            continue
        rel = path.relative_to(dest).as_posix()
        base = rel[:-len(".import")] if rel.endswith(".import") else rel
        if base not in written and not rel.endswith(".md"):
            path.unlink()
            removed += 1
    return removed
