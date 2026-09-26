"""fx_placements.json: looping effects on scenery that burns, glows or splashes.

Effect names are the ones Tools/ContentForge/fx/ambient.py builds into Client/assets/original/fx.
"""
import math

from .placing import axes

CAMPFIRE = "o_amb_campfire"
WARP_STONE = "o_amb_warpstone"
PORTAL = "o_amb_portal"
WATERFALL = "o_amb_waterfall"
LAVA = "o_amb_lava"
TORCH = "o_amb_torch"

ON_MODEL = {"cf_campfire": (CAMPFIRE, 0.1), "cf_warp_stone": (WARP_STONE, 0.0), "cf_portal": (PORTAL, 0.0),
            "cf_lava_rock_a": (LAVA, 0.0)}
GATE_TORCHES = [(-3.7, 4.6, 3.4), (3.7, 4.6, 3.4)]
GATEHOUSE_PREFIX = "cf_gatehouse_"


def entry(name, x, y, z, scale=1.0):
    return {"fx": name, "p": [round(x, 2), round(y, 3), round(z, 2)], "s": round(scale, 3), "q": [0.0, 0.0, 0.0, 1.0]}


def build(hf, items):
    out = []
    for it in items:
        x, y, z = it["p"]
        name = it["name"]
        if name in ON_MODEL:
            fx, lift = ON_MODEL[name]
            out.append(entry(fx, x, y + lift, z, max(it["s"][0], it["s"][2]) if fx == LAVA else 1.0))
        elif name.startswith(GATEHOUSE_PREFIX):
            theta = 2.0 * math.atan2(it["r"][1], it["r"][3])
            ex, ez = axes(theta)
            for lx, ly, lz in GATE_TORCHES:
                px = x + ex[0] * lx + ez[0] * lz
                pz = z + ex[1] * lx + ez[1] * lz
                out.append(entry(TORCH, px, y + ly, pz))
    for foot in hf.falls:
        out.append(entry(WATERFALL, foot[0], foot[1], foot[2]))
    return out
