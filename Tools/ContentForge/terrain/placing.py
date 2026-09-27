"""Scenery placements in zone-local metres and the collision solids they bring.

Yaw convention (matches SceneryBuilder.PlacementTransform): a placement rotation of theta about y maps
the model's local +x to zone direction (-cos theta, sin theta) and local +z to (sin theta, cos theta).
"""
import math

import numpy as np

from props.models import MODELS

BOX_SINK = 1.5


def yaw_facing(dx, dz):
    return math.atan2(dx, dz)


def yaw_along(ux, uz):
    return math.atan2(uz, -ux)


def axes(theta):
    return np.array([-math.cos(theta), math.sin(theta)]), np.array([math.sin(theta), math.cos(theta)])


class Placements:
    def __init__(self, hf):
        self.hf = hf
        self.items = []
        self.solids = []
        self.floors = []
        self.discs = []
        self.keep = None

    def ground(self, x, z, radius=0.0):
        g, h = self.hf.g, self.hf.H
        if radius <= 0:
            return float(g.sample(h, x, z))
        a = np.linspace(0, 2 * np.pi, 8, endpoint=False)
        xs = np.concatenate([[x], x + np.cos(a) * radius])
        zs = np.concatenate([[z], z + np.sin(a) * radius])
        return float(np.min(g.sample(h, xs, zs)))

    def free(self, x, z, r):
        for (cx, cz, cr) in self.discs:
            if (x - cx) ** 2 + (z - cz) ** 2 < (r + cr) ** 2:
                return False
        return True

    def add(self, name, x, z, theta=0.0, scale=(1.0, 1.0, 1.0), y=None, sink=0.1, footprint=None,
            event=None, collide=True, fit=0.7):
        if self.keep is not None and not self.keep(name):
            return None
        model = MODELS[name]
        x, z, theta = float(x), float(z), float(theta)
        if isinstance(scale, (int, float, np.floating)):
            scale = (float(scale),) * 3
        r = model.radius * max(scale[0], scale[2])
        if y is None:
            y = self.ground(x, z, r * fit) - sink
        y = float(y)
        item = {"name": name, "p": [round(x, 2), round(y, 3), round(z, 2)],
                "r": [0.0, round(math.sin(theta / 2), 5), 0.0, round(math.cos(theta / 2), 5)],
                "s": [round(s, 3) for s in scale]}
        if event is not None:
            item.update({"e": event[0], "et": event[1], "b": event[2], "n": event[3]})
        self.items.append(item)
        self.discs.append((x, z, r if footprint is None else footprint))
        if collide:
            self.add_collision(model, x, y, z, theta, scale)
        return item

    def add_collision(self, model, x, y, z, theta, scale):
        ex, ez = axes(theta)
        sx, sy, sz = scale
        for shape in model.collision:
            if shape[0] == "box":
                _, cx, cy, cz, bx, by, bz = shape
                c = np.array([x, z]) + ex * cx * sx + ez * cz * sz
                self.solids.append({"c": c, "ex": ex, "ez": ez, "hx": bx * sx / 2, "hz": bz * sz / 2,
                                    "y0": y + cy * sy - BOX_SINK, "y1": y + (cy + by) * sy})
            elif shape[0] == "floor":
                _, cx, cy, cz, fx, fz = shape
                c = np.array([x, z]) + ex * cx * sx + ez * cz * sz
                self.floors.append({"c": c, "ex": ex, "ez": ez, "hx": fx * sx / 2, "hz": fz * sz / 2,
                                    "y": y + cy * sy})

    def blocks_point(self, p, clearance):
        p = np.asarray(p, float)
        for s in self.solids:
            d = p - s["c"]
            if abs(d @ s["ex"]) < s["hx"] + clearance and abs(d @ s["ez"]) < s["hz"] + clearance:
                return True
        return False
