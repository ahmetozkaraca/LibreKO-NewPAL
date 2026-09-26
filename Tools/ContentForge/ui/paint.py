"""Small numpy painter for icons and cursors: shapes as masks, bevel shading, materials, glow."""
import math

import cv2
import numpy as np
from PIL import Image, ImageDraw

LIGHT = np.array([-0.55, -0.65, 0.85])
LIGHT = LIGHT / np.linalg.norm(LIGHT)
HALF = LIGHT + np.array([0.0, 0.0, 1.0])
HALF = HALF / np.linalg.norm(HALF)


def rgb(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)], dtype=np.float32)


def mix(a, b, t):
    return a + (b - a) * t


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


class Canvas:
    def __init__(self, size, bg=None):
        self.size = size
        self.rgb = np.zeros((size, size, 3), np.float32)
        self.a = np.zeros((size, size), np.float32)
        if bg is not None:
            self.rgb[:] = bg
            self.a[:] = 1.0

    def over(self, color, alpha):
        alpha = np.clip(alpha, 0.0, 1.0)
        col = color if np.ndim(color) == 3 else np.broadcast_to(np.asarray(color, np.float32), self.rgb.shape)
        out_a = alpha + self.a * (1 - alpha)
        safe = np.maximum(out_a, 1e-6)[..., None]
        self.rgb = (col * alpha[..., None] + self.rgb * (self.a * (1 - alpha))[..., None]) / safe
        self.a = out_a

    def add(self, color, amount):
        col = np.asarray(color, np.float32)
        self.rgb = self.rgb + col * np.clip(amount, 0, None)[..., None]
        self.a = np.maximum(self.a, np.clip(amount, 0, 1))

    def image(self):
        arr = np.dstack([np.clip(self.rgb, 0, 1), np.clip(self.a, 0, 1)])
        return Image.fromarray((arr * 255 + 0.5).astype(np.uint8), "RGBA")


def grid(size):
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)
    return (x + 0.5) / size, (y + 0.5) / size


def poly_mask(size, pts, supersample=2):
    s = size * supersample
    img = Image.new("L", (s, s), 0)
    ImageDraw.Draw(img).polygon([(float(x) * s, float(y) * s) for x, y in pts], fill=255)
    if supersample > 1:
        img = img.resize((size, size), Image.BOX)
    return np.asarray(img, np.float32) / 255.0


def ellipse_mask(size, cx, cy, rx, ry, supersample=2):
    s = size * supersample
    img = Image.new("L", (s, s), 0)
    ImageDraw.Draw(img).ellipse([(cx - rx) * s, (cy - ry) * s, (cx + rx) * s, (cy + ry) * s], fill=255)
    if supersample > 1:
        img = img.resize((size, size), Image.BOX)
    return np.asarray(img, np.float32) / 255.0


def ring_mask(size, cx, cy, r, w):
    return np.clip(ellipse_mask(size, cx, cy, r + w / 2, r + w / 2) - ellipse_mask(size, cx, cy, r - w / 2, r - w / 2), 0, 1)


def line_mask(size, pts, width, supersample=2):
    s = size * supersample
    img = Image.new("L", (s, s), 0)
    d = ImageDraw.Draw(img)
    d.line([(x * s, y * s) for x, y in pts], fill=255, width=max(1, int(round(width * s))), joint="curve")
    r = width * s / 2
    for x, y in (pts[0], pts[-1]):
        d.ellipse([x * s - r, y * s - r, x * s + r, y * s + r], fill=255)
    if supersample > 1:
        img = img.resize((size, size), Image.BOX)
    return np.asarray(img, np.float32) / 255.0


def ribbon(spine, widths):
    """Polygon around a polyline spine; widths are half-widths per spine point (left, right) or scalar."""
    spine = np.asarray(spine, np.float64)
    n = len(spine)
    left, right = [], []
    for i in range(n):
        a = spine[max(i - 1, 0)]
        b = spine[min(i + 1, n - 1)]
        d = b - a
        d = d / (np.linalg.norm(d) + 1e-9)
        nrm = np.array([-d[1], d[0]])
        w = widths[i]
        wl, wr = (w, w) if np.isscalar(w) else w
        left.append(spine[i] + nrm * wl)
        right.append(spine[i] - nrm * wr)
    return left + right[::-1]


def curve(p0, p1, p2, n=24):
    t = np.linspace(0, 1, n)[:, None]
    p0, p1, p2 = (np.asarray(p, np.float64) for p in (p0, p1, p2))
    return (1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t ** 2 * p2


def transform(pts, angle_deg=0.0, scale=1.0, center=(0.5, 0.5), offset=(0.0, 0.0)):
    a = math.radians(angle_deg)
    c, s = math.cos(a), math.sin(a)
    out = []
    for x, y in pts:
        dx, dy = (x - 0.5) * scale, (y - 0.5) * scale
        out.append((center[0] + offset[0] + dx * c - dy * s, center[1] + offset[1] + dx * s + dy * c))
    return out


def dist_inside(mask):
    m = (mask > 0.5).astype(np.uint8)
    if not m.any():
        return np.zeros_like(mask)
    return cv2.distanceTransform(m, cv2.DIST_L2, 5).astype(np.float32)


def dilate(mask, px):
    if px <= 0:
        return mask
    k = int(math.ceil(px))
    ker = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * k + 1, 2 * k + 1))
    return cv2.dilate(mask, ker)


def blur(a, sigma):
    if sigma <= 0:
        return a
    return cv2.GaussianBlur(a, (0, 0), sigma)


def height(mask, bevel_px, profile="round"):
    d = dist_inside(mask)
    t = np.clip(d / max(bevel_px, 1e-3), 0, 1)
    if profile == "round":
        h = np.sqrt(1 - (1 - t) ** 2)
    elif profile == "ridge":
        h = t
    else:
        h = smooth(0, 1, t)
    return blur(h.astype(np.float32), 0.8) * (mask > 0.02)


def normals(h, strength):
    gy, gx = np.gradient(h * strength)
    n = np.dstack([-gx, -gy, np.ones_like(h)])
    return n / np.linalg.norm(n, axis=2, keepdims=True)


def light_terms(n):
    lam = np.clip(np.einsum("ijk,k->ij", n, LIGHT), 0, 1)
    spec = np.clip(np.einsum("ijk,k->ij", n, HALF), 0, 1)
    return lam, spec


def metal(n, tint, gloss=40.0, spec=1.0, dark=0.18):
    ry = 2 * n[..., 2] * n[..., 1]
    up = -ry
    env = np.interp(up, [-1.0, -0.35, -0.05, 0.12, 0.45, 1.0], [0.45, 0.32, 0.12, 0.95, 0.7, 1.05])
    lam, sp = light_terms(n)
    base = np.asarray(tint, np.float32)
    col = base[None, None, :] * (dark + (1 - dark) * env)[..., None]
    col = col * (0.55 + 0.6 * lam)[..., None]
    col = col + (sp ** gloss * spec)[..., None] * mix(base, np.ones(3, np.float32), 0.6)[None, None, :]
    return col


def matte(n, tint, amb=0.38, spec=0.12, gloss=10.0, tex=None):
    lam, sp = light_terms(n)
    base = np.asarray(tint, np.float32)[None, None, :]
    if tex is not None:
        base = base * tex[..., None]
    col = base * (amb + (1 - amb) * lam * 1.15)[..., None]
    return col + (sp ** gloss * spec)[..., None]


def gem(n, h, tint, core=1.0):
    lam, sp = light_terms(n)
    base = np.asarray(tint, np.float32)[None, None, :]
    inner = (1 - h) * 0.35 + h ** 2 * 0.55 * core
    col = base * (0.35 + 0.9 * inner + 0.3 * lam)[..., None]
    return col + (sp ** 60 * 1.3)[..., None] + (sp ** 8 * 0.15)[..., None]


def value_noise(size, cells, seed, octaves=3):
    rng = np.random.default_rng(seed)
    out = np.zeros((size, size), np.float32)
    amp, total = 1.0, 0.0
    for o in range(octaves):
        c = cells * (2 ** o)
        g = rng.random((c + 1, c + 1)).astype(np.float32)
        out += cv2.resize(g, (size, size), interpolation=cv2.INTER_CUBIC) * amp
        total += amp
        amp *= 0.5
    return out / total


class Part:
    """One shaded piece: mask + material. Painted with a dark outline so pieces read at 32 px."""

    def __init__(self, mask, kind="metal", tint="#b0b4bc", bevel=10, profile="round", strength=None,
                 gloss=40.0, outline=4.0, outline_col="#0b0907", tex=None, emissive=None, spec=None):
        self.mask = mask
        self.kind = kind
        self.tint = rgb(tint) if isinstance(tint, str) else np.asarray(tint, np.float32)
        self.bevel = bevel
        self.profile = profile
        self.strength = strength if strength is not None else 3.0 / max(bevel, 1) * 6
        self.gloss = gloss
        self.outline = outline
        self.outline_col = rgb(outline_col)
        self.tex = tex
        self.emissive = emissive
        self.spec = spec

    def paint(self, cv):
        if self.outline > 0:
            ol = np.clip(dilate(self.mask, self.outline), 0, 1)
            ol = blur(ol, 0.7)
            cv.over(self.outline_col, ol * 0.92)
        h = height(self.mask, self.bevel, self.profile)
        n = normals(h, self.strength)
        if self.kind == "metal":
            col = metal(n, self.tint, self.gloss, spec=1.0 if self.spec is None else self.spec)
            if self.tex is not None:
                col = col * self.tex[..., None]
        elif self.kind == "gem":
            col = gem(n, h, self.tint)
        elif self.kind == "flat":
            col = np.broadcast_to(self.tint, cv.rgb.shape).copy()
        else:
            col = matte(n, self.tint, tex=self.tex, spec=0.12 if self.spec is None else self.spec, gloss=self.gloss)
        if self.emissive is not None:
            col = col + self.emissive
        cv.over(col, self.mask)
        return h


def glow(cv, mask, color, sigma, strength=1.0):
    g = blur(mask.astype(np.float32), sigma)
    g = g / (g.max() + 1e-6)
    cv.add(rgb(color) if isinstance(color, str) else color, g * strength)


def downsample(img, size):
    small = img.resize((size, size), Image.LANCZOS)
    return small


def frame(img, gold="#d9b86a", inner="#050403"):
    """Gold 1 px border with a black inner line, drawn at the final pixel size."""
    arr = np.asarray(img.convert("RGBA"), np.float32).copy()
    s = arr.shape[0]
    g = np.array([*[int(gold[i:i + 2], 16) for i in (1, 3, 5)], 255], np.float32)
    k = np.array([*[int(inner[i:i + 2], 16) for i in (1, 3, 5)], 255], np.float32)
    arr[1, 1:s - 1] = k
    arr[s - 2, 1:s - 1] = k
    arr[1:s - 1, 1] = k
    arr[1:s - 1, s - 2] = k
    arr[0, :] = g
    arr[s - 1, :] = g
    arr[:, 0] = g
    arr[:, s - 1] = g
    dim = g * 0.62
    dim[3] = 255
    for (y, x) in ((0, 0), (0, s - 1), (s - 1, 0), (s - 1, s - 1)):
        arr[y, x] = dim
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA")


def sharpen(img, amount=0.45):
    arr = np.asarray(img, np.float32)
    rgbp = arr[..., :3]
    soft = cv2.GaussianBlur(rgbp, (0, 0), 0.8)
    out = rgbp + (rgbp - soft) * amount
    arr = arr.copy()
    arr[..., :3] = np.clip(out, 0, 255)
    return Image.fromarray(arr.astype(np.uint8), "RGBA")
