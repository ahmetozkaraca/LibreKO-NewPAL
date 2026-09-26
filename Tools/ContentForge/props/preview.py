"""Render a contact sheet of every model (painter's algorithm, sun lighting) for a visual check.

python Tools/ContentForge/props/preview.py <out.png>
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

from props.build import build_model  # noqa: E402
from props.models import MODELS  # noqa: E402

CELL = 200
SUN = np.array([0.5, 0.8, 0.35])


def render(prims, size=CELL):
    img = Image.new("RGB", (size, size), (70, 80, 95))
    draw = ImageDraw.Draw(img)
    pos = np.concatenate([p["positions"] for p in prims])
    nrm = np.concatenate([p["normals"] for p in prims])
    col = np.concatenate([p["colors"] for p in prims])
    glow = np.concatenate([np.full(len(p["positions"]), "emissive" in p["material"]) for p in prims])
    yaw, pitch = np.radians(35), np.radians(28)
    ry = np.array([[np.cos(yaw), 0, np.sin(yaw)], [0, 1, 0], [-np.sin(yaw), 0, np.cos(yaw)]])
    rx = np.array([[1, 0, 0], [0, np.cos(pitch), -np.sin(pitch)], [0, np.sin(pitch), np.cos(pitch)]])
    v = pos @ (rx @ ry).T
    lo, hi = v.min(axis=0), v.max(axis=0)
    scale = (size * 0.86) / max(hi[0] - lo[0], hi[1] - lo[1], 1e-3)
    cx, cy = (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2
    sx = (v[:, 0] - cx) * scale + size / 2
    sy = size / 2 - (v[:, 1] - cy) * scale
    tri = np.arange(len(pos)).reshape(-1, 3)
    depth = v[tri, 2].mean(axis=1)
    sun = SUN / np.linalg.norm(SUN)
    for t in tri[np.argsort(depth)]:
        n = nrm[t[0]]
        light = 1.0 if glow[t[0]] else 0.35 + 0.65 * max(0.0, float(n @ sun))
        c = tuple(int(min(255, x * light * 255)) for x in col[t[0]])
        draw.polygon([(sx[i], sy[i]) for i in t], fill=c)
    return img


def main():
    out = sys.argv[1]
    names = sorted(MODELS)
    cols = 10
    rows = (len(names) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * CELL, rows * CELL), (40, 40, 40))
    draw = ImageDraw.Draw(sheet)
    for i, name in enumerate(names):
        img = render(build_model(MODELS[name]))
        x, y = (i % cols) * CELL, (i // cols) * CELL
        sheet.paste(img, (x, y))
        draw.text((x + 4, y + 4), name[3:], fill=(255, 255, 255))
    sheet.save(out)


if __name__ == "__main__":
    main()
