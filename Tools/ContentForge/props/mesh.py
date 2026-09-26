"""Flat-shaded low-poly mesh construction with numpy.

Coordinates are glTF/Godot model space: y up, metres, the model stands on y = 0.
Every primitive is built around a local centre and oriented outward before its transform.
"""
import numpy as np


def T(x=0.0, y=0.0, z=0.0):
    m = np.eye(4)
    m[:3, 3] = (x, y, z)
    return m


def S(x=1.0, y=None, z=None):
    y = x if y is None else y
    z = x if z is None else z
    return np.diag([x, y, z, 1.0])


def Ry(a):
    c, s = np.cos(a), np.sin(a)
    m = np.eye(4)
    m[0, 0], m[0, 2], m[2, 0], m[2, 2] = c, s, -s, c
    return m


def Rx(a):
    c, s = np.cos(a), np.sin(a)
    m = np.eye(4)
    m[1, 1], m[1, 2], m[2, 1], m[2, 2] = c, -s, s, c
    return m


def Rz(a):
    c, s = np.cos(a), np.sin(a)
    m = np.eye(4)
    m[0, 0], m[0, 1], m[1, 0], m[1, 1] = c, -s, s, c
    return m


def apply(xf, pts):
    pts = np.asarray(pts, dtype=np.float64)
    flat = pts.reshape(-1, 3)
    out = flat @ xf[:3, :3].T + xf[:3, 3]
    return out.reshape(pts.shape)


def face_normals(tris):
    n = np.cross(tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0])
    ln = np.linalg.norm(n, axis=1, keepdims=True)
    return n / np.maximum(ln, 1e-12)


def orient(tris, centre):
    n = face_normals(tris)
    c = tris.mean(axis=1)
    flip = np.einsum("ij,ij->i", n, c - np.asarray(centre)) < 0
    tris = tris.copy()
    tris[flip] = tris[flip][:, [0, 2, 1]]
    return tris


def _ico():
    t = (1.0 + 5 ** 0.5) / 2.0
    v = np.array([[-1, t, 0], [1, t, 0], [-1, -t, 0], [1, -t, 0], [0, -1, t], [0, 1, t], [0, -1, -t], [0, 1, -t],
                  [t, 0, -1], [t, 0, 1], [-t, 0, -1], [-t, 0, 1]], dtype=np.float64)
    f = np.array([[0, 11, 5], [0, 5, 1], [0, 1, 7], [0, 7, 10], [0, 10, 11], [1, 5, 9], [5, 11, 4], [11, 10, 2],
                  [10, 7, 6], [7, 1, 8], [3, 9, 4], [3, 4, 2], [3, 2, 6], [3, 6, 8], [3, 8, 9], [4, 9, 5],
                  [2, 4, 11], [6, 2, 10], [8, 6, 7], [9, 8, 1]])
    return v / np.linalg.norm(v, axis=1, keepdims=True), f


def sphere_faces(subdiv):
    v, f = _ico()
    verts = list(v)
    for _ in range(subdiv):
        cache = {}

        def mid(a, b):
            key = (min(a, b), max(a, b))
            if key not in cache:
                m = verts[a] + verts[b]
                verts.append(m / np.linalg.norm(m))
                cache[key] = len(verts) - 1
            return cache[key]

        nf = []
        for a, b, c in f:
            ab, bc, ca = mid(a, b), mid(b, c), mid(c, a)
            nf += [[a, ab, ca], [b, bc, ab], [c, ca, bc], [ab, bc, ca]]
        f = np.array(nf)
    return np.array(verts), f


class Mesh:
    def __init__(self, seed=0):
        self.rng = np.random.default_rng(seed)
        self.parts = {}

    def add(self, tris, color, jitter=0.05, part="body"):
        tris = np.asarray(tris, dtype=np.float64).reshape(-1, 3, 3)
        if callable(color):
            col = np.asarray(color(face_normals(tris), tris.mean(axis=1)), dtype=np.float64)
        else:
            col = np.broadcast_to(np.asarray(color, dtype=np.float64), (len(tris), 3)).copy()
        if jitter:
            col = col * (1.0 + self.rng.uniform(-jitter, jitter, (len(tris), 1)))
        tris_l, cols_l = self.parts.setdefault(part, ([], []))
        tris_l.append(tris)
        cols_l.append(np.clip(col, 0.0, 1.0))
        return self

    def box(self, size, color, xf=None, jitter=0.05, part="body", top=None):
        sx, sy, sz = (s / 2.0 for s in size)
        c = np.array([[x, y, z] for x in (-sx, sx) for y in (-sy, sy) for z in (-sz, sz)])
        quads = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        tris = []
        for a, b, cc, d in quads:
            tris += [[c[a], c[b], c[cc]], [c[a], c[cc], c[d]]]
        tris = orient(np.array(tris) + [0, sy, 0], [0, sy, 0])
        if top is not None:
            base = color

            def color(n, _c):
                return np.where(n[:, 1:2] > 0.5, np.asarray(top, float), np.asarray(base, float))
        return self.add(apply(xf if xf is not None else np.eye(4), tris), color, jitter, part)

    def frustum(self, r0, r1, h, sides, color, xf=None, jitter=0.05, part="body", caps=True, phase=0.0,
                y0=0.0, wobble=0.0):
        a = phase + np.arange(sides) * 2 * np.pi / sides
        rr0 = r0 * (1 + wobble * self.rng.uniform(-1, 1, sides)) if wobble else np.full(sides, r0)
        rr1 = r1 * (1 + wobble * self.rng.uniform(-1, 1, sides)) if wobble else np.full(sides, r1)
        bot = np.stack([np.cos(a) * rr0, np.full(sides, y0), np.sin(a) * rr0], axis=1)
        top = np.stack([np.cos(a) * rr1, np.full(sides, y0 + h), np.sin(a) * rr1], axis=1)
        tris = []
        for i in range(sides):
            j = (i + 1) % sides
            tris.append([bot[i], bot[j], top[j]])
            if r1 > 0:
                tris.append([bot[i], top[j], top[i]])
        if caps:
            cb = np.array([0, y0, 0])
            tris += [[cb, bot[(i + 1) % sides], bot[i]] for i in range(sides)]
            if r1 > 0:
                ct = np.array([0, y0 + h, 0])
                tris += [[ct, top[i], top[(i + 1) % sides]] for i in range(sides)]
        tris = orient(np.array(tris), [0, y0 + h * 0.5 if r1 > 0 else y0 + h * 0.25, 0])
        return self.add(apply(xf if xf is not None else np.eye(4), tris), color, jitter, part)

    def blob(self, radii, color, xf=None, subdiv=1, noise=0.18, jitter=0.07, part="body", flat_bottom=None):
        v, f = sphere_faces(subdiv)
        k = self.rng.normal(size=(4, 3))
        k /= np.linalg.norm(k, axis=1, keepdims=True)
        ph = self.rng.uniform(0, 2 * np.pi, 4)
        disp = sum(np.cos(3.0 * v @ k[i] + ph[i]) for i in range(4)) / 4.0
        p = v * (1.0 + noise * disp)[:, None] * np.asarray(radii, float)
        if flat_bottom is not None:
            p[:, 1] = np.maximum(p[:, 1], flat_bottom)
        tris = p[f]
        n_ref = face_normals(v[f])
        n_new = face_normals(tris)
        bad = np.einsum("ij,ij->i", n_ref, n_new) < 0
        tris[bad] = tris[bad][:, [0, 2, 1]]
        return self.add(apply(xf if xf is not None else np.eye(4), tris), color, jitter, part)

    def gable(self, length, width, height, roof, gable_color, xf=None, part="body"):
        hx, hz = length / 2.0, width / 2.0
        prof = [(-hz, 0.0), (hz, 0.0), (0.0, height)]
        p = [np.array([x, y, z]) for x in (-hx, hx) for (z, y) in prof]
        tris = [[p[0], p[1], p[2]], [p[3], p[5], p[4]],
                [p[0], p[3], p[4]], [p[0], p[4], p[1]],
                [p[1], p[4], p[5]], [p[1], p[5], p[2]],
                [p[2], p[5], p[3]], [p[2], p[3], p[0]]]
        tris = orient(np.array(tris), [0, height / 3.0, 0])

        def color(n, _c):
            return np.where(np.abs(n[:, 0:1]) > 0.9, np.asarray(gable_color, float), np.asarray(roof, float))
        return self.add(apply(xf if xf is not None else np.eye(4), tris), color, 0.04, part)

    def panel(self, w, h, color, xf=None, part="body"):
        p = np.array([[-w / 2, 0, 0], [w / 2, 0, 0], [w / 2, h, 0], [-w / 2, h, 0]])
        tris = np.array([[p[0], p[1], p[2]], [p[0], p[2], p[3]], [p[0], p[2], p[1]], [p[0], p[3], p[2]]])
        return self.add(apply(xf if xf is not None else np.eye(4), tris), color, 0.03, part)

    def arrays(self, ao_height=0.0, ao_min=1.0):
        out = {}
        for part, (tris_l, cols_l) in self.parts.items():
            tris = np.concatenate(tris_l)
            cols = np.concatenate(cols_l)
            pos = tris.reshape(-1, 3)
            nrm = np.repeat(face_normals(tris), 3, axis=0)
            col = np.repeat(cols, 3, axis=0)
            if ao_height > 0:
                ao = ao_min + (1.0 - ao_min) * np.clip(pos[:, 1] / ao_height, 0.0, 1.0)
                col = col * ao[:, None]
            out[part] = (pos, nrm, np.clip(col, 0, 1))
        return out
