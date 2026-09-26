"""Warp list for the client: warps.json with names, descriptions and image stems.

The warp images themselves are engine renders made by Tools/ContentForge/renders/render.py.
"""
import json
from pathlib import Path

NAME_KINDS = ("town", "castle_town", "castle", "entrance", "ruins", "chamber", "arena", "monument")


def load_design(repo):
    return json.loads((Path(repo) / "Tools" / "ContentForge" / "zones" / "design.json").read_text(encoding="utf-8"))


def zone_by_id(design):
    out = {}
    for z in design["zones"]:
        for i in z["ids"]:
            out[i] = z
    return out


def title(name):
    return " ".join(w.capitalize() for w in name.split("_"))


def arrival_point(zone, arrival):
    return zone["arrivals"].get(arrival) or zone["arrivals"]["default"]


def destination_name(zone, arrival):
    ax, az = arrival_point(zone, arrival)
    named = [(f["name"], f["center"]) for f in zone["features"] if f["kind"] in NAME_KINDS]
    named += [(g["name"], g["at"]) for g in zone["gates"] if g["kind"] == "portal"]
    if not named:
        return title(zone["stem"])
    best = min(named, key=lambda n: (n[1][0] - ax) ** 2 + (n[1][1] - az) ** 2)
    return title(best[0])


def warp_entries(design):
    """Warp ids per Tools/ContentForge/AGENTS.md: firstZoneId * 100 + running index per source zone."""
    zones = zone_by_id(design)
    entries = []
    for zone in design["zones"]:
        index = 0
        for gate in zone["gates"]:
            if gate["kind"] != "warp_list":
                continue
            for target in gate["targets"]:
                index += 1
                dest = zones[target["zone"]]
                entries.append(dict(id=zone["ids"][0] * 100 + index, source=zone, target=target, dest=dest))
    return entries


def image_stem(dest, arrival):
    return f"{dest['stem']}_{arrival}"


def describe(dest, target, name):
    lo = target.get("minLevel", 0)
    hi = target.get("maxLevel", 0)
    biome = dest["biome"][0].upper() + dest["biome"][1:]
    zl, zh = dest["levels"]
    parts = [f"You will be taken to {name}.", f"{biome}."]
    if lo and hi:
        parts.append(f"Open to levels {lo} to {hi}.")
    elif lo:
        parts.append(f"Requires level {lo}.")
    parts.append(f"Suited to levels {zl} to {zh}.")
    if dest.get("pvp"):
        parts.append("Players of the other nation can attack you here.")
    return " ".join(parts)


def warp_table(design):
    table = {}
    for e in warp_entries(design):
        arrival = e["target"].get("arrival", "default")
        name = destination_name(e["dest"], arrival)
        table[str(e["id"])] = {
            "n": name,
            "d": describe(e["dest"], e["target"], name),
            "img": image_stem(e["dest"], arrival),
            "lo": e["target"].get("minLevel", 0),
            "hi": e["target"].get("maxLevel", 0),
        }
    return table


def run(step, repo, out_root):
    repo = Path(repo)
    design = load_design(repo)
    oroot = Path(out_root) if out_root else repo / "Client" / "assets"
    if step == "warps":
        warps(design, oroot)


def warps(design, oroot):
    out = oroot / "original" / "warp"
    out.mkdir(parents=True, exist_ok=True)
    table = warp_table(design)
    body = json.dumps(dict(sorted(table.items(), key=lambda kv: int(kv[0]))), indent=1, ensure_ascii=False)
    (out / "warps.json").write_text(body + "\n", encoding="utf-8", newline="\n")
    (out / "warps.json.import").write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8", newline="\n")
    print(f"warps: {len(table)} entries")
