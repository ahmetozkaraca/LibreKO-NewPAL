"""Timber bridges on stone piers over the river, on the decks the terrain generator publishes in
`terrain3d/out/<stem>_regions.json` (`bridges`: deck ends `a` and `b`, deck height, width). The deck and
railing collision stays the terrain's (its `cf_bridge_stone` placements, which are no longer drawn)."""
import json
import math
from pathlib import Path

from .compose import STRUCTURE

V = "village/"
REGIONS = Path(__file__).resolve().parents[1] / "terrain3d" / "out"
TILE = 2.0
RAIL_INSET = 0.2
PIER_DEPTH = 7.0
PIER_SPACING = 9.0
BEAM_OFFSET = 1.0


def load(stem):
    path = REGIONS / f"{stem}_regions.json"
    return json.loads(path.read_text(encoding="utf-8")).get("bridges", []) if path.exists() else []


def build(stem, lamp):
    """Bridge pieces; `lamp(x, z, yaw)` returns the pieces of a lamp post and its light."""
    items, lights = [], []
    for b in load(stem):
        (x0, z0), (x1, z1) = b["a"], b["b"]
        deck, width = b["deck"], b["width"]
        cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
        length = math.hypot(x1 - x0, z1 - z0)
        ax, az = (x1 - x0) / length, (z1 - z0) / length
        theta = math.atan2(az, -ax)
        nx, nz = math.sin(theta), math.cos(theta)

        def at(t, u):
            return cx + ax * t + nx * u, cz + az * t + nz * u

        n = max(1, math.ceil(length / TILE))
        stretch = length / (n * TILE)
        across = width / (4 * TILE)
        for i in range(n):
            t = (i + 0.5) * TILE * stretch - length / 2
            for k in range(4):
                u = (k + 0.5) * TILE * across - width / 2
                x, z = at(t, u)
                items.append([V + "Floor_WoodDark", x, deck + 0.02, z, theta, [stretch, 1.0, across], STRUCTURE])
            for side in (-1.0, 1.0):
                x, z = at(t, side * (width / 2 - RAIL_INSET))
                items.append([V + "Prop_WoodenFence_Single", x, deck, z, theta, [stretch, 1.25, 1.0], STRUCTURE])
                x, z = at(t, side * (width / 2 + 0.05 - BEAM_OFFSET))
                items.append([V + "HoleCover_Straight", x, deck - 0.12, z, theta + (math.pi if side > 0 else 0.0),
                              [stretch, 1.6, 1.0], STRUCTURE])
        piers = max(1, int(length // PIER_SPACING))
        for k in range(piers):
            t = (k + 0.5) * length / piers - length / 2
            x, z = at(t, 0.0)
            items.append([V + "Stairs_Exterior_SingleSideThick", x, deck - PIER_DEPTH - 0.15, z, theta,
                          [3.0, PIER_DEPTH, width / 2.0], STRUCTURE])
        for end in (-1.0, 1.0):
            for side in (-1.0, 1.0):
                x, z = at(end * (length / 2 + 1.2), side * (width / 2 + 0.6))
                pieces, light = lamp(x, z, theta + (math.pi / 2 if end > 0 else -math.pi / 2))
                items += pieces
                lights.append(light)
    return items, lights
