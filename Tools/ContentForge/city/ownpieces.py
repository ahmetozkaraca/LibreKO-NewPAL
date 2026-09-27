"""Small pieces the kits lack, generated here (project license): the fountain's water surface."""
import base64
import json
import math
import struct
from pathlib import Path

WATER = {"baseColorFactor": [0.1, 0.2, 0.23, 0.86], "metallicFactor": 0.0, "roughnessFactor": 0.04}


def octagon():
    r = 1.0 / math.cos(math.pi / 8)
    pts = [(0.0, 0.0)] + [(r * math.cos(math.pi / 8 + k * math.pi / 4), r * math.sin(math.pi / 8 + k * math.pi / 4))
                          for k in range(8)]
    idx = []
    for k in range(8):
        idx += [0, 1 + (k + 1) % 8, 1 + k]
    return pts, idx


def gltf(pts, idx, material):
    pos = b"".join(struct.pack("<3f", x, 0.0, z) for x, z in pts)
    nrm = b"".join(struct.pack("<3f", 0.0, 1.0, 0.0) for _ in pts)
    uv = b"".join(struct.pack("<2f", x * 0.5 + 0.5, z * 0.5 + 0.5) for x, z in pts)
    ind = b"".join(struct.pack("<H", i) for i in idx)
    ind += b"\0" * (-len(ind) % 4)
    data = pos + nrm + uv + ind
    xs, zs = [p[0] for p in pts], [p[1] for p in pts]
    n = len(pts)
    views = [(0, len(pos), 34962), (len(pos), len(nrm), 34962), (len(pos) + len(nrm), len(uv), 34962),
             (len(pos) + len(nrm) + len(uv), len(idx) * 2, 34963)]
    return {
        "asset": {"version": "2.0", "generator": "LibreKO ContentForge city/ownpieces.py"},
        "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"mesh": 0, "name": "Water"}],
        "meshes": [{"primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2}, "indices": 3,
                                    "material": 0}]}],
        "materials": [{"name": "Water", "alphaMode": "BLEND", "doubleSided": True, "pbrMetallicRoughness": material}],
        "buffers": [{"byteLength": len(data),
                     "uri": "data:application/octet-stream;base64," + base64.b64encode(data).decode()}],
        "bufferViews": [{"buffer": 0, "byteOffset": o, "byteLength": ln, "target": t} for o, ln, t in views],
        "accessors": [
            {"bufferView": 0, "componentType": 5126, "count": n, "type": "VEC3",
             "min": [min(xs), 0.0, min(zs)], "max": [max(xs), 0.0, max(zs)]},
            {"bufferView": 1, "componentType": 5126, "count": n, "type": "VEC3"},
            {"bufferView": 2, "componentType": 5126, "count": n, "type": "VEC2"},
            {"bufferView": 3, "componentType": 5123, "count": len(idx), "type": "SCALAR"},
        ],
    }


PIECES = {"Water_Octagon": lambda: gltf(*octagon(), WATER)}


def write(pieces, out):
    out = Path(out)
    out.mkdir(parents=True, exist_ok=True)
    written = set()
    for piece in pieces:
        (out / f"{piece}.gltf").write_text(json.dumps(PIECES[piece](), separators=(",", ":")), encoding="utf-8",
                                           newline="\n")
        written.add(f"own/{piece}.gltf")
    return written
