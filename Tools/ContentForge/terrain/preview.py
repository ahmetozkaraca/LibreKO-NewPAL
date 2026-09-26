"""Top-down preview: ground colours, hill shading, water, scenery dots, collision walls and design points."""
import numpy as np
from PIL import Image, ImageDraw

from .geo import CELL

MIN_PX = 900


def category(name):
    if "tree" in name or "bush" in name:
        return (22, 70, 26) if "dead" not in name else (90, 70, 50)
    if any(k in name for k in ("rock", "boulder", "cliff", "stalag", "ice_spike")):
        return (120, 118, 112)
    if any(k in name for k in ("wall", "tower", "gate", "keep", "palisade")):
        return (240, 240, 235)
    if any(k in name for k in ("house", "tent", "yurt", "stall", "watchtower")):
        return (200, 60, 40)
    if "warp" in name or "portal" in name:
        return (60, 230, 255)
    if "bridge" in name:
        return (150, 100, 50)
    return (230, 200, 90)


def render(hf, names, splat, colors, pl, coll, reach, path):
    n = hf.g.n
    pal = np.array([colors[k] for k in names], float) / 255.0
    a, b, t = splat[..., 0], splat[..., 1], splat[..., 2] / 255.0
    col = pal[a] * (1 - t[..., None]) + pal[b] * t[..., None]
    col *= (0.75 + 0.5 * splat[..., 3:4] / 255.0)
    gz, gx = np.gradient(hf.H, CELL)
    nrm = np.stack([-gx, np.ones_like(gx), -gz], -1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    sun = np.array([-0.5, 0.75, 0.45])
    shade = np.clip(nrm @ (sun / np.linalg.norm(sun)), 0, 1)
    col *= (0.35 + 0.75 * shade)[..., None]
    if hf.level is not None:
        wet = (hf.H < hf.level) & ~hf.frozen
        depth = np.clip((hf.level - hf.H) / 4.0, 0, 1)
        water = np.array([0.20, 0.42, 0.55]) * (1 - 0.5 * depth[..., None])
        col = np.where(wet[..., None], col * 0.25 + water * 0.75, col)
    unreachable = ~reach & (hf.blocked < 0.5)
    col = np.where(unreachable[..., None], col * 0.8, col)
    img = Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8)[::-1], "RGB")
    scale = max(1.0, MIN_PX / n)
    size = int(n * scale)
    img = img.resize((size, size), Image.BILINEAR)
    d = ImageDraw.Draw(img)
    k = size / hf.g.size

    def xy(x, z):
        return x * k, size - z * k

    for a_, b_ in coll.segments:
        d.line([xy(*a_), xy(*b_)], fill=(255, 0, 200), width=1)
    for it in pl.items:
        x, _, z = it["p"]
        c = category(it["name"])
        r = 1.5 if c[1] != 70 else 1.0
        if "wall" in it["name"] or "palisade" in it["name"] or "bridge" in it["name"]:
            r = 2.0
        px, pz = xy(x, z)
        d.ellipse([px - r, pz - r, px + r, pz + r], fill=c)
    for _, p in hf.points:
        px, pz = xy(*p)
        d.line([px - 4, pz, px + 4, pz], fill=(255, 255, 0), width=2)
        d.line([px, pz - 4, px, pz + 4], fill=(255, 255, 0), width=2)
    d.text((6, 6), f"{hf.stem}  {int(hf.g.size)} m  h {hf.H.min():.0f}..{hf.H.max():.0f}  props {len(pl.items)}",
           fill=(255, 255, 255))
    img.save(path)
