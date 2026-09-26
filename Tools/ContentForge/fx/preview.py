"""Preview renderer: texture contact sheets and composed effect frames that follow the client's fx shaders."""

import math
import os

import numpy as np
from PIL import Image, ImageDraw

PITCH = math.radians(32.0)
SIN_P, COS_P = math.sin(PITCH), math.cos(PITCH)


def contact_sheets(textures, out_dir, per_page=48, thumb=112, cols=8):
    names = sorted(textures)
    pages = []
    for page in range(0, len(names), per_page):
        chunk = names[page:page + per_page]
        rows = (len(chunk) + cols - 1) // cols
        sheet = Image.new("RGB", (cols * thumb, rows * (thumb + 14)), (18, 20, 26))
        draw = ImageDraw.Draw(sheet)
        for i, name in enumerate(chunk):
            rgba = textures[name]
            img = Image.fromarray((np.clip(rgba, 0, 1) * 255).astype(np.uint8), "RGBA")
            img.thumbnail((thumb - 6, thumb - 6))
            bg = Image.new("RGB", img.size, (28, 30, 38))
            bg.paste(img, (0, 0), img)
            x, y = (i % cols) * thumb, (i // cols) * (thumb + 14)
            sheet.paste(bg, (x + 3, y + 3))
            draw.text((x + 3, y + thumb - 2), name[2:][:22], fill=(200, 200, 210))
        path = os.path.join(out_dir, f"textures_{page // per_page:02d}.png")
        sheet.save(path)
        pages.append(path)
    return pages


class Canvas:
    def __init__(self, size, metres, floor=0.35):
        self.size = size
        self.scale = size / metres
        self.origin = (size / 2, size * (1 - floor))
        yy = np.linspace(0, 1, size)[:, None]
        base = np.array([0.05, 0.06, 0.09]) * (1 - yy) + np.array([0.12, 0.12, 0.13]) * yy
        self.rgb = np.repeat(base[:, None, :], size, axis=1).reshape(size, size, 3).astype(np.float32)

    def project(self, x, y, z):
        sy = y * COS_P - z * SIN_P
        return self.origin[0] + x * self.scale, self.origin[1] - sy * self.scale

    def splat(self, tex, cx, cy, w, h, angle, add, gain, alpha, squash=1.0, uv=None):
        if w <= 0 or h <= 0 or alpha <= 0.002:
            return
        half = 0.5 * max(w, h) * self.scale * 1.42
        x0, x1 = int(max(0, cx - half)), int(min(self.size, cx + half + 1))
        hy = half * max(squash, 0.05) + 1
        y0, y1 = int(max(0, cy - hy)), int(min(self.size, cy + hy + 1))
        if x0 >= x1 or y0 >= y1:
            return
        px, py = np.meshgrid(np.arange(x0, x1) + 0.5 - cx, np.arange(y0, y1) + 0.5 - cy)
        py = py / max(squash, 1e-3)
        c, s = math.cos(-angle), math.sin(-angle)
        lx = (px * c - py * s) / (w * self.scale)
        ly = (px * s + py * c) / (h * self.scale)
        u0, v0, du, dv = uv if uv else (0.0, 0.0, 1.0, 1.0)
        inside = (np.abs(lx) < 0.5) & (np.abs(ly) < 0.5)
        if not inside.any():
            return
        th, tw = tex.shape[:2]
        tu = ((u0 + (lx + 0.5) * du) * tw).astype(int).clip(0, tw - 1)
        tv = ((v0 + (ly + 0.5) * dv) * th).astype(int).clip(0, th - 1)
        sample = tex[tv, tu]
        a = sample[..., 3:4] * alpha * inside[..., None]
        region = self.rgb[y0:y1, x0:x1]
        if add:
            region += sample[..., :3] * a * gain
        else:
            region[:] = region * (1 - a) + sample[..., :3] * gain * a

    def triangle(self, tex, pts, uvs, add, alpha):
        (ax, ay), (bx, by), (cx, cy) = pts
        x0, x1 = int(max(0, min(ax, bx, cx))), int(min(self.size, max(ax, bx, cx) + 1))
        y0, y1 = int(max(0, min(ay, by, cy))), int(min(self.size, max(ay, by, cy) + 1))
        if x0 >= x1 or y0 >= y1:
            return
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-6:
            return
        px, py = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
        w0 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / den
        w1 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / den
        w2 = 1 - w0 - w1
        inside = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
        if not inside.any():
            return
        u = w0 * uvs[0][0] + w1 * uvs[1][0] + w2 * uvs[2][0]
        v = w0 * uvs[0][1] + w1 * uvs[1][1] + w2 * uvs[2][1]
        th, tw = tex.shape[:2]
        sample = tex[((v % 1.0) * th).astype(int).clip(0, th - 1), ((u % 1.0) * tw).astype(int).clip(0, tw - 1)]
        a = sample[..., 3:4] * alpha * inside[..., None]
        region = self.rgb[y0:y1, x0:x1]
        if add:
            region += sample[..., :3] * a
        else:
            region[:] = region * (1 - a) + sample[..., :3] * a

    def image(self):
        return Image.fromarray((np.clip(self.rgb, 0, 1) ** (1 / 1.1) * 255).astype(np.uint8), "RGB")


def part_total(p):
    return p["fadeIn"] + p["life"] + p["fadeOut"] if p["life"] > 0.001 else 0.0


def part_alpha(p, t):
    total = part_total(p)
    if total > 0.001:
        if p["fadeIn"] > 0.001 and t < p["fadeIn"]:
            return t / p["fadeIn"]
        if p["fadeOut"] > 0.001 and t > p["fadeIn"] + p["life"]:
            return max(0.0, (total - t) / p["fadeOut"])
        return 1.0
    return min(1.0, t / p["fadeIn"]) if p["fadeIn"] > 0.001 else 1.0


def shown(p, t):
    total = part_total(p)
    return t >= 0 and not (total > 0.001 and t >= total)


def atlas_uv(p, t):
    cols, rows = p.get("atlas", [1, 1])
    frames = p.get("atlasFrames", cols * rows)
    frame = max(0, math.floor(p["texFPS"] * t)) if p["texFPS"] > 0 else 0
    cell = frame % frames if p.get("frameWrap") else min(frame, frames - 1)
    return ((cell % cols) / cols, (cell // cols) / rows, 1 / cols, 1 / rows)


def matrix_angle(p):
    m = p.get("matrix")
    return math.atan2(m[4], m[0]) if m else 0.0


def draw_board(cv, p, t, textures):
    if not shown(p, t):
        return
    a = part_alpha(p, t)
    add = p["blend"] == "add"
    boost = min(p.get("num", 1), 4)
    stems = p["tex"]
    layer = 0
    if len(stems) > 1 and p["texFPS"] > 0:
        frame = math.floor(p["texFPS"] * t)
        layer = frame % len(stems) if p.get("frameWrap") else min(frame, len(stems) - 1)
    tex = textures[stems[layer]]
    w = max(0.001, p["sizeW"] + p["sizeVel"][0] * t + 0.5 * p["sizeAccel"][0] * t * t)
    h = max(0.001, p["sizeH"] + p["sizeVel"][1] * t + 0.5 * p["sizeAccel"][1] * t * t)
    pos = [p["initPos"][i] + p["initVel"][i] * t + 0.5 * p["accel"][i] * t * t for i in range(3)]
    uv = atlas_uv(p, t) if "atlas" in p else None
    if p.get("flat"):
        cx, cy = cv.project(pos[0], p.get("gap", 0.0), pos[2])
        cv.splat(tex, cx, cy, w, h, p["rotVel"][1] * t, add, boost * a if add else boost, 1.0 if add else a,
                 squash=SIN_P, uv=uv)
    else:
        cx, cy = cv.project(*pos)
        cv.splat(tex, cx, cy, w, h, p["rotVel"][0] * t + matrix_angle(p), add, boost * a if add else boost,
                 1.0 if add else a, uv=uv)


def draw_mesh(cv, p, t, textures, shapes):
    if not shown(p, t):
        return
    shape = shapes[p["meshRef"]]
    surf = shape["parts"][0]
    tex = textures[surf["tex"]]
    a = part_alpha(p, t)
    scale = [max(0.0, p["unitScale"][i] + p["scaleVel"][i] * t + 0.5 * p["scaleAccel"][i] * t * t) for i in range(3)]
    pos = [p["initPos"][i] + p["initVel"][i] * t for i in range(3)]
    spin = p["rotVel"][1] * t
    c, s = math.cos(spin), math.sin(spin)
    move = p.get("textureMove", [0, 0]) if p.get("textureMoveDirection") else [0, 0]
    verts = np.array(surf["pos"]).reshape(-1, 3)
    uvs = np.array(surf["uv"]).reshape(-1, 2) + np.array(move) * t
    pts = []
    for vx, vy, vz in verts:
        x, y, z = vx * scale[0], vy * scale[1], vz * scale[2]
        x, z = x * c + z * s, -x * s + z * c
        pts.append(cv.project(x + pos[0], y + pos[1], z + pos[2]))
    idx = surf["idx"]
    for k in range(0, len(idx), 3):
        i, j, m = idx[k], idx[k + 1], idx[k + 2]
        cv.triangle(tex, (pts[i], pts[j], pts[m]), (uvs[i], uvs[j], uvs[m]), p["blend"] == "add", a)


def spread_dir(rng, spread, direction):
    sr = math.radians(spread)
    a1 = (rng.random() * 2 - 1) * sr
    a2 = (rng.random() * 2 - 1) * sr
    dxz = np.array([math.sin(a1), 0, math.cos(a1)])
    dyz_y, dyz_z = math.sin(a2), math.cos(a2)
    dyz_z = dyz_z / max(1e-4, math.sqrt(abs(dyz_z)))
    sd = np.array([dxz[0] * dyz_z, dyz_y, dxz[2] * dyz_z])
    d = np.array(direction, float)
    d = d / np.linalg.norm(d) if np.linalg.norm(d) > 0 else np.array([0, 0, 1.0])
    b = np.cross([0, 1, 0], d)
    b = b / np.linalg.norm(b) if np.linalg.norm(b) > 1e-4 else np.array([0, 0, 1.0])
    nrm = np.cross(b, d)
    v = b * sd[0] + nrm * sd[1] + d * sd[2]
    return v / max(1e-6, np.linalg.norm(v))


def draw_particles(cv, p, t, textures, seed):
    tex = textures[p["tex"][0]]
    cycle = max(0.01, p["lifeMax"])
    single = p["emitInterval"] > 0.001 and p["life"] > 0.001 and p["emitInterval"] >= p["life"]
    if single:
        amount = max(1, min(p["numCreate"], p["numParticles"]))
    elif p["emitInterval"] > 0.001:
        amount = max(1, min(round(cycle * p["numCreate"] / p["emitInterval"]), p["numParticles"]))
    else:
        amount = p["numParticles"]
    expl = min(0.85, p["emitInterval"] / cycle) if cycle > 0.01 else 0.0
    emit_end = p["fadeIn"] + p["life"] if p["life"] > 0.001 else 0.0
    life_rand = min(1.0, max(0.0, (cycle - p["lifeMin"]) / cycle))
    ramp = p.get("colorLUT")
    add = p["blend"] == "add"
    tt = t - p["startTime"]
    for i in range(amount):
        phase = i / amount * (1 - expl) * cycle
        local = tt - phase
        if tt < 0 or local < 0:
            continue
        rnd = math.floor(local / cycle)
        birth = rnd * cycle + phase
        age = local - rnd * cycle
        if single and rnd > 0:
            continue
        if emit_end > 0 and birth >= emit_end:
            continue
        rng = np.random.default_rng(seed * 7919 + i * 131 + int(rnd) * 17)
        life = cycle * (1 - life_rand * rng.random())
        if age >= life:
            continue
        box = rng.random(3) * 2 - 1
        d = spread_dir(rng, p["spread"], p["emitDir"])
        sr = rng.random()
        start = np.array(p["emitBoxCentre"]) + box * np.array(p["emitBoxExtent"])
        if p.get("emitType") == 2:
            start = start - np.array(p.get("gatherPoint", [0, 0, 0]))
            reach = np.linalg.norm(start)
            travel = start * max(0.0, 1 - p["speed"] * age / reach) if reach > 1e-4 else start
        else:
            travel = start + d * p["speed"] * age
        emitter = np.array(p["initPos"]) + np.array(p["initVel"]) * birth
        centre = emitter + travel + 0.5 * np.array(p["gravity"]) * age * age
        size = (p["sizeMin"] + (p["sizeMax"] - p["sizeMin"]) * sr) + np.array(p["sizeVel"]) * age
        if size.max() <= 0:
            continue
        color = np.ones(4)
        if ramp:
            rt = min(1.0, age / max(life, 1e-4)) * (len(ramp) - 1)
            k = min(int(rt), len(ramp) - 2)
            f = rt - k
            color = np.array(ramp[k]) * (1 - f) + np.array(ramp[k + 1]) * f
        cols, rows = p.get("atlas", [1, 1])
        frames = p.get("atlasFrames", cols * rows)
        cell = math.floor(age * p["texFPS"]) % frames if p["texFPS"] > 0 else 0
        uv = ((cell % cols) / cols, (cell // cols) / rows, 1 / cols, 1 / rows)
        tinted = tex.copy()
        tinted[..., :3] *= color[:3]
        cx, cy = cv.project(*centre)
        cv.splat(tinted, cx, cy, size[0], size[1], age * p["rollRate"], add, 1.0, color[3],
                 squash=SIN_P if p.get("rotAbs") else 1.0, uv=uv)


ORDER = {"BillBoard": 1, "Mesh": 0, "Particles": 2}


def render(definition, t, textures, shapes, size=320, metres=6.0, travel=None):
    cv = Canvas(size, metres)
    parts = definition["parts"]
    order = sorted(range(len(parts)), key=lambda i: (-1 if parts[i].get("flat") else ORDER[parts[i]["type"]], i))
    for i in order:
        p = parts[i]
        if p["type"] == "BillBoard":
            draw_board(cv, p, t, textures)
        elif p["type"] == "Mesh":
            draw_mesh(cv, p, t, textures, shapes)
        else:
            draw_particles(cv, p, t, textures, i + 1)
    return cv.image()


def frames_sheet(effects, names, textures, shapes, path, times=(0.08, 0.25, 0.5, 0.9), size=240):
    rows = []
    for name, metres in names:
        definition = effects[name]
        row = Image.new("RGB", (size * len(times) + 150, size), (10, 10, 12))
        draw = ImageDraw.Draw(row)
        draw.text((6, 6), name, fill=(230, 230, 230))
        for k, t in enumerate(times):
            row.paste(render(definition, t, textures, shapes, size, metres), (150 + k * size, 0))
            draw.text((150 + k * size + 4, 4), f"{t:.2f}s", fill=(160, 160, 160))
        rows.append(row)
    sheet = Image.new("RGB", (rows[0].width, size * len(rows)))
    for i, row in enumerate(rows):
        sheet.paste(row, (0, i * size))
    sheet.save(path)
    return path
