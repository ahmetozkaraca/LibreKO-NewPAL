"""Grid helpers: zone-local metres, arrays indexed [row = z / cell, col = x / cell]."""
import numpy as np

CELL = 4.0


def smoothstep(e0, e1, x):
    t = np.clip((np.asarray(x, dtype=np.float64) - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


class Grid:
    def __init__(self, size_m):
        self.size = float(size_m)
        self.n = int(size_m / CELL) + 1
        coords = np.arange(self.n) * CELL
        self.X, self.Z = np.meshgrid(coords, coords)

    def dist(self, p):
        return np.hypot(self.X - p[0], self.Z - p[1])

    def sample(self, field, x, z):
        gx = np.clip(np.asarray(x, dtype=np.float64) / CELL, 0, self.n - 1.000001)
        gz = np.clip(np.asarray(z, dtype=np.float64) / CELL, 0, self.n - 1.000001)
        x0 = np.floor(gx).astype(int)
        z0 = np.floor(gz).astype(int)
        fx, fz = gx - x0, gz - z0
        a = field[z0, x0] * (1 - fx) + field[z0, x0 + 1] * fx
        b = field[z0 + 1, x0] * (1 - fx) + field[z0 + 1, x0 + 1] * fx
        return a * (1 - fz) + b * fz

    def slope_deg(self, h):
        gz, gx = np.gradient(h, CELL)
        return np.degrees(np.arctan(np.hypot(gx, gz)))

    def edge_dist(self):
        return np.minimum(np.minimum(self.X, self.size - self.X), np.minimum(self.Z, self.size - self.Z))


def box_blur(a, radius, axis, wrap=False):
    if radius < 1:
        return a
    r = int(radius)
    mode = "wrap" if wrap else "edge"
    pad = [(0, 0)] * a.ndim
    pad[axis] = (r + 1, r)
    p = np.pad(a, pad, mode=mode)
    c = np.cumsum(p, axis=axis)
    hi = np.take(c, np.arange(2 * r + 1, c.shape[axis]), axis=axis)
    lo = np.take(c, np.arange(0, c.shape[axis] - 2 * r - 1), axis=axis)
    return (hi - lo) / (2 * r + 1)


def blur(a, radius_cells, passes=3, wrap=False):
    out = np.asarray(a, dtype=np.float64)
    r = max(1, int(round(radius_cells / np.sqrt(passes))))
    for _ in range(passes):
        out = box_blur(out, r, 0, wrap)
        out = box_blur(out, r, 1, wrap)
    return out


def densify(points, step=4.0):
    pts = np.asarray(points, dtype=np.float64)
    out = [pts[0]]
    for a, b in zip(pts[:-1], pts[1:]):
        n = max(1, int(np.ceil(np.linalg.norm(b - a) / step)))
        for i in range(1, n + 1):
            out.append(a + (b - a) * i / n)
    return np.array(out)


def polyline_dist(grid_x, grid_z, pts, with_param=False):
    """Distance from every grid point to a polyline; optionally the arc length of the closest point."""
    best = np.full(grid_x.shape, np.inf)
    param = np.zeros(grid_x.shape)
    run = 0.0
    for a, b in zip(pts[:-1], pts[1:]):
        d = b - a
        ln2 = float(d @ d)
        if ln2 < 1e-9:
            continue
        t = np.clip(((grid_x - a[0]) * d[0] + (grid_z - a[1]) * d[1]) / ln2, 0.0, 1.0)
        dist = np.hypot(grid_x - (a[0] + t * d[0]), grid_z - (a[1] + t * d[1]))
        closer = dist < best
        best = np.where(closer, dist, best)
        if with_param:
            param = np.where(closer, run + t * np.sqrt(ln2), param)
        run += np.sqrt(ln2)
    return (best, param) if with_param else best


def point_polyline_dist(p, pts):
    p = np.asarray(p, dtype=np.float64)
    best = np.inf
    for a, b in zip(pts[:-1], pts[1:]):
        d = b - a
        ln2 = float(d @ d)
        t = 0.0 if ln2 < 1e-9 else np.clip(float((p - a) @ d) / ln2, 0.0, 1.0)
        best = min(best, float(np.linalg.norm(p - (a + t * d))))
    return best


def arc_lengths(pts):
    seg = np.linalg.norm(np.diff(pts, axis=0), axis=1)
    return np.concatenate([[0.0], np.cumsum(seg)])


def smooth_polyline(pts, passes=4, keep_ends=True):
    p = np.asarray(pts, dtype=np.float64).copy()
    for _ in range(passes):
        q = p.copy()
        q[1:-1] = (p[:-2] + 2 * p[1:-1] + p[2:]) / 4.0
        if not keep_ends:
            q[0], q[-1] = p[0], p[-1]
        p = q
    return p


def smooth_1d(values, radius):
    v = np.asarray(values, dtype=np.float64)
    if len(v) < 3 or radius < 1:
        return v
    out = v
    for _ in range(3):
        out = box_blur(out, radius, 0)
    return out
