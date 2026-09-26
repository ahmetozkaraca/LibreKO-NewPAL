"""Minimal binary glTF 2.0 writer for flat-shaded, vertex-coloured meshes."""
import json
import struct

import numpy as np

ARRAY_BUFFER = 34962
FLOAT = 5126
UNSIGNED_BYTE = 5121
TRIANGLES = 4


def srgb_to_linear(c):
    c = np.clip(np.asarray(c, dtype=np.float64), 0.0, 1.0)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def _pad(data, fill):
    return data + fill * ((4 - len(data) % 4) % 4)


def write_glb(path, name, primitives):
    """primitives: list of dicts with positions (n,3), normals (n,3), colors (n,3) sRGB 0..1,
    and material dict (name, roughness, emissive)."""
    blob = bytearray()
    views, accessors, prims, materials = [], [], [], []

    def add_view(arr):
        nonlocal blob
        offset = len(blob)
        raw = arr.tobytes()
        blob += raw
        blob += b"\0" * ((4 - len(blob) % 4) % 4)
        views.append({"buffer": 0, "byteOffset": offset, "byteLength": len(raw), "target": ARRAY_BUFFER})
        return len(views) - 1

    for p in primitives:
        pos = np.ascontiguousarray(p["positions"], dtype=np.float32)
        nrm = np.ascontiguousarray(p["normals"], dtype=np.float32)
        lin = srgb_to_linear(p["colors"])
        col = np.empty((len(pos), 4), dtype=np.uint8)
        col[:, :3] = np.round(lin * 255.0)
        col[:, 3] = 255
        a_pos = len(accessors)
        accessors.append({"bufferView": add_view(pos), "componentType": FLOAT, "count": len(pos), "type": "VEC3",
                          "min": [float(v) for v in pos.min(axis=0)], "max": [float(v) for v in pos.max(axis=0)]})
        accessors.append({"bufferView": add_view(nrm), "componentType": FLOAT, "count": len(nrm), "type": "VEC3"})
        accessors.append({"bufferView": add_view(col), "componentType": UNSIGNED_BYTE, "normalized": True,
                          "count": len(col), "type": "VEC4"})
        m = p["material"]
        mat = {"name": m["name"],
               "pbrMetallicRoughness": {"baseColorFactor": [1.0, 1.0, 1.0, 1.0], "metallicFactor": 0.0,
                                        "roughnessFactor": m.get("roughness", 0.9)}}
        if "emissive" in m:
            mat["emissiveFactor"] = [float(v) for v in srgb_to_linear(m["emissive"])]
        materials.append(mat)
        prims.append({"attributes": {"POSITION": a_pos, "NORMAL": a_pos + 1, "COLOR_0": a_pos + 2},
                      "material": len(materials) - 1, "mode": TRIANGLES})

    doc = {
        "asset": {"version": "2.0", "generator": "LibreKO ContentForge props"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"name": name, "mesh": 0}],
        "meshes": [{"name": name, "primitives": prims}],
        "materials": materials,
        "accessors": accessors,
        "bufferViews": views,
        "buffers": [{"byteLength": len(blob)}],
    }
    js = _pad(json.dumps(doc, separators=(",", ":")).encode("utf-8"), b" ")
    bin_chunk = _pad(bytes(blob), b"\0")
    total = 12 + 8 + len(js) + 8 + len(bin_chunk)
    with open(path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, total))
        f.write(struct.pack("<I4s", len(js), b"JSON"))
        f.write(js)
        f.write(struct.pack("<I4s", len(bin_chunk), b"BIN\0"))
        f.write(bin_chunk)
