"""Timber bridges on stone piers over the river, where the terrain generator put its bridges
(`moradon_bridges.json`: deck centre and height, yaw, length = 10 m x s[0], deck 7 m wide). The deck and
railing collision stays the terrain's."""
import json
import math
from pathlib import Path

from .compose import STRUCTURE

V = "village/"
HERE = Path(__file__).resolve().parent
FILE = HERE / "moradon_bridges.json"
MODEL_LENGTH = 10.0
DECK_WIDTH = 7.0
TILE = 2.0
RAIL_OFF = 3.3
PIER_DEPTH = 7.0
PIER_SPACING = 9.0
BEAM_OFFSET = 1.0


def load():
    return json.loads(FILE.read_text(encoding="utf-8")) if FILE.exists() else []


def build(lamp):
    """Bridge pieces; `lamp(x, z, yaw)` returns the pieces of a lamp post and its light."""
    items, lights = [], []
    for b in load():
        cx, deck, cz = b["p"]
        theta = 2.0 * math.atan2(b["r"][1], b["r"][3])
        length = MODEL_LENGTH * b["s"][0]
        ax, az = -math.cos(theta), math.sin(theta)
        nx, nz = math.sin(theta), math.cos(theta)

        def at(t, u):
            return cx + ax * t + nx * u, cz + az * t + nz * u

        n = max(1, math.ceil(length / TILE))
        stretch = length / (n * TILE)
        across = DECK_WIDTH / (4 * TILE)
        for i in range(n):
            t = (i + 0.5) * TILE * stretch - length / 2
            for k in range(4):
                u = (k + 0.5) * TILE * across - DECK_WIDTH / 2
                x, z = at(t, u)
                items.append([V + "Floor_WoodDark", x, deck + 0.02, z, theta, [stretch, 1.0, across], STRUCTURE])
            for side in (-1.0, 1.0):
                x, z = at(t, side * RAIL_OFF)
                items.append([V + "Prop_WoodenFence_Single", x, deck, z, theta, [stretch, 1.25, 1.0], STRUCTURE])
                x, z = at(t, side * (DECK_WIDTH / 2 + 0.05 - BEAM_OFFSET))
                items.append([V + "HoleCover_Straight", x, deck - 0.12, z, theta + (math.pi if side > 0 else 0.0),
                              [stretch, 1.6, 1.0], STRUCTURE])
        piers = max(1, int(length // PIER_SPACING))
        for k in range(piers):
            t = (k + 0.5) * length / piers - length / 2
            x, z = at(t, 0.0)
            items.append([V + "Stairs_Exterior_SingleSideThick", x, deck - PIER_DEPTH - 0.15, z, theta,
                          [3.0, PIER_DEPTH, DECK_WIDTH / 2.0], STRUCTURE])
        for end in (-1.0, 1.0):
            for side in (-1.0, 1.0):
                x, z = at(end * (length / 2 + 1.2), side * (DECK_WIDTH / 2 + 0.6))
                pieces, light = lamp(x, z, theta + (math.pi / 2 if end > 0 else -math.pi / 2))
                items += pieces
                lights.append(light)
    return items, lights
