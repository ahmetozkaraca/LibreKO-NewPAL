"""Read zones/design.json and derive the lists the terrain builder needs."""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
DESIGN = os.path.join(os.path.dirname(HERE), "zones", "design.json")

DIRECTIONS = {"north": (0.0, 1.0), "south": (0.0, -1.0), "east": (1.0, 0.0), "west": (-1.0, 0.0)}
FLAT_KINDS = {"town", "castle_town", "castle", "camp", "outpost", "arena", "entrance", "chamber", "monument"}
KARUS, ELMORAD = 1, 2


def load():
    with open(DESIGN, encoding="utf-8") as f:
        return json.load(f)


def must_walk(zone):
    """Every point the design says must be walkable and above water, with a label."""
    pts = []
    for name, p in zone.get("npcSpots", {}).items():
        pts.append((f"npc:{name}", p))
    for key in ("arrivals", "start", "respawn"):
        for name, p in zone.get(key, {}).items():
            pts.append((f"{key}:{name}", p))
    for g in zone.get("gates", []):
        pts.append((f"gate:{g['name']}", g["at"]))
    for s in zone.get("spawnAreas", []):
        pts.append((f"spawn:{s['name']}", s["center"]))
    return pts


def flat_features(zone):
    return [f for f in zone.get("features", []) if f["kind"] in FLAT_KINDS]


def feature_nation(name):
    if "karus" in name:
        return KARUS
    if "elmorad" in name:
        return ELMORAD
    return 0


def warp_gates(zone):
    """warp_list gates in order with the object event fields their scenery object carries: the event id is
    the id of the gate's first warp and belong is the nation all its targets share."""
    first = zone["ids"][0]
    out = []
    running = 0
    for g in zone.get("gates", []):
        if g["kind"] != "warp_list":
            continue
        nations = {t.get("nation") for t in g["targets"]}
        belong = {"karus": KARUS, "elmorad": ELMORAD}.get(next(iter(nations)), 0) if len(nations) == 1 else 0
        out.append({"gate": g, "event": first * 100 + running + 1, "belong": belong})
        running += len(g["targets"])
    return out


def portals(zone):
    return [g for g in zone.get("gates", []) if g["kind"] == "portal"]
