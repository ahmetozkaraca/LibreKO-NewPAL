"""Grid helpers at any cell size: zone-local metres, arrays indexed [row = z / cell, col = x / cell]."""
import numpy as np

from terrain.noise import fbm, ridged


def smoothstep(e0, e1, x):
    t = np.clip((np.asarray(x, dtype=np.float64) - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


class Grid:
    def __init__(self, size_m, cell, origin=(0.0, 0.0), n=None):
        self.size = float(size_m)
        self.cell = float(cell)
        self.ox, self.oz = float(origin[0]), float(origin[1])
        self.n = int(round(size_m / cell)) + 1 if n is None else n
        xs = self.ox + np.arange(self.n) * self.cell
        zs = self.oz + np.arange(self.n) * self.cell
        self.X, self.Z = np.meshgrid(xs, zs)

    def dist(self, p):
        return np.hypot(self.X - p[0], self.Z - p[1])

    def sample(self, field, x, z):
        gx = np.clip((np.asarray(x, dtype=np.float64) - self.ox) / self.cell, 0, self.n - 1.000001)
        gz = np.clip((np.asarray(z, dtype=np.float64) - self.oz) / self.cell, 0, self.n - 1.000001)
        x0 = np.floor(gx).astype(int)
        z0 = np.floor(gz).astype(int)
        fx, fz = gx - x0, gz - z0
        a = field[z0, x0] * (1 - fx) + field[z0, x0 + 1] * fx
        b = field[z0 + 1, x0] * (1 - fx) + field[z0 + 1, x0 + 1] * fx
        return a * (1 - fz) + b * fz

    def slope_deg(self, h):
        gz, gx = np.gradient(h, self.cell)
        return np.degrees(np.arctan(np.hypot(gx, gz)))

    def normal_y(self, h):
        gz, gx = np.gradient(h, self.cell)
        return 1.0 / np.sqrt(1.0 + gx * gx + gz * gz)

    def fb(self, scale, seed, octaves=5):
        return fbm(self.X / scale, self.Z / scale, seed, octaves)

    def rg(self, scale, seed, octaves=5):
        return ridged(self.X / scale, self.Z / scale, seed, octaves)

    def window(self, lo_x, hi_x, lo_z, hi_z):
        c0 = max(0, int(np.floor((lo_x - self.ox) / self.cell)))
        c1 = min(self.n, int(np.ceil((hi_x - self.ox) / self.cell)) + 1)
        r0 = max(0, int(np.floor((lo_z - self.oz) / self.cell)))
        r1 = min(self.n, int(np.ceil((hi_z - self.oz) / self.cell)) + 1)
        return slice(r0, r1), slice(c0, c1)


def densify(points, step):
    pts = np.asarray(points, dtype=np.float64)
    out = [pts[0]]
    for a, b in zip(pts[:-1], pts[1:]):
        n = max(1, int(np.ceil(np.linalg.norm(b - a) / step)))
        for i in range(1, n + 1):
            out.append(a + (b - a) * i / n)
    return np.array(out)


def catmull(points, step):
    """Centripetal-ish Catmull-Rom through the control points, resampled every `step` metres."""
    p = np.asarray(points, dtype=np.float64)
    if len(p) < 3:
        return densify(p, step)
    ext = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = [p[0]]
    for i in range(1, len(ext) - 2):
        p0, p1, p2, p3 = ext[i - 1], ext[i], ext[i + 1], ext[i + 2]
        n = max(2, int(np.ceil(np.linalg.norm(p2 - p1) / step)))
        for t in np.linspace(0, 1, n + 1)[1:]:
            t2, t3 = t * t, t * t * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2
                              + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    return densify(np.array(out), step)


def arc(pts):
    return np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])


def polyline_field(g, pts, reach, values=None):
    """Distance from every grid point to the polyline within `reach` metres (inf beyond), with the arc length
    of the closest point and, if given, the per-vertex `values` interpolated at that point."""
    dist = np.full(g.X.shape, np.inf)
    param = np.zeros(g.X.shape)
    val = np.zeros(g.X.shape) if values is not None else None
    s = arc(pts)
    for k, (a, b) in enumerate(zip(pts[:-1], pts[1:])):
        d = b - a
        ln2 = float(d @ d)
        if ln2 < 1e-12:
            continue
        rs, cs = g.window(min(a[0], b[0]) - reach, max(a[0], b[0]) + reach,
                          min(a[1], b[1]) - reach, max(a[1], b[1]) + reach)
        X, Z = g.X[rs, cs], g.Z[rs, cs]
        t = np.clip(((X - a[0]) * d[0] + (Z - a[1]) * d[1]) / ln2, 0.0, 1.0)
        dd = np.hypot(X - (a[0] + t * d[0]), Z - (a[1] + t * d[1]))
        cur = dist[rs, cs]
        closer = dd < cur
        cur[closer] = dd[closer]
        param[rs, cs][closer] = (s[k] + t * np.sqrt(ln2))[closer]
        if val is not None:
            val[rs, cs][closer] = (values[k] + (values[k + 1] - values[k]) * t)[closer]
    return dist, param, val


def polygon_sd(g, poly):
    """Signed distance to a closed polygon (negative inside)."""
    p = np.asarray(poly, dtype=np.float64)
    closed = np.vstack([p, p[:1]])
    d = np.full(g.X.shape, np.inf)
    inside = np.zeros(g.X.shape, dtype=bool)
    for a, b in zip(closed[:-1], closed[1:]):
        e = b - a
        ln2 = float(e @ e)
        if ln2 < 1e-12:
            continue
        t = np.clip(((g.X - a[0]) * e[0] + (g.Z - a[1]) * e[1]) / ln2, 0.0, 1.0)
        d = np.minimum(d, np.hypot(g.X - (a[0] + t * e[0]), g.Z - (a[1] + t * e[1])))
        cond = (a[1] > g.Z) != (b[1] > g.Z)
        xi = a[0] + (g.Z - a[1]) * e[0] / np.where(np.abs(e[1]) < 1e-12, 1e-12, e[1])
        inside ^= cond & (g.X < xi)
    return np.where(inside, -d, d)


def blur(a, radius_cells, passes=3):
    out = np.asarray(a, dtype=np.float64)
    r = max(1, int(round(radius_cells / np.sqrt(passes))))
    for _ in range(passes):
        for axis in (0, 1):
            pad = [(0, 0), (0, 0)]
            pad[axis] = (r + 1, r)
            p = np.pad(out, pad, mode="edge")
            c = np.cumsum(p, axis=axis)
            hi = np.take(c, np.arange(2 * r + 1, c.shape[axis]), axis=axis)
            lo = np.take(c, np.arange(0, c.shape[axis] - 2 * r - 1), axis=axis)
            out = (hi - lo) / (2 * r + 1)
    return out


def smooth_1d(values, radius, passes=3):
    v = np.asarray(values, dtype=np.float64)
    r = int(radius)
    if len(v) < 3 or r < 1:
        return v
    for _ in range(passes):
        p = np.pad(v, (r + 1, r), mode="edge")
        c = np.cumsum(p)
        v = (c[2 * r + 1:] - c[:-2 * r - 1]) / (2 * r + 1)
    return v
