"""Render steps from terrain: warp list and images, minimaps, menu backgrounds."""
import json
import math
import zlib
from pathlib import Path

import numpy as np

import terrain_render as tr

NAME_KINDS = ("town", "castle_town", "castle", "entrance", "ruins", "chamber", "arena", "monument")

WARP_SIZE = (162, 186)
LOGIN_SIZE = (1448, 1086)
WIDE_SIZE = (1672, 941)
CLOSING_SIZE = (1402, 1122)

TIMES = {
    "golden": dict(sky=dict(zenith="#3a5a8a", horizon="#f0b070", sun_dir=(-0.8, 0.16, 0.45), sun_col=(2.4, 1.6, 0.9),
                            glow_col="#ff9a40", clouds=0.45, fog_dist=1400.0, fog_col="#e0a878"),
                   sun=(2.1, 1.5, 0.95), amb=(0.34, 0.36, 0.48), warm=(1.05, 1.0, 0.92), exposure=1.0),
    "noon": dict(sky=dict(zenith="#2a64b8", horizon="#a8c8e8", sun_dir=(-0.3, 0.8, 0.45), sun_col=(2.0, 1.9, 1.7),
                          glow_col="#fff0d0", clouds=0.35, fog_dist=2200.0, fog_col="#b8d0e8"),
                 sun=(1.7, 1.62, 1.5), amb=(0.42, 0.48, 0.6), warm=(1.0, 1.0, 1.0), exposure=0.95),
    "morning": dict(sky=dict(zenith="#4a78b0", horizon="#d8d8d0", sun_dir=(0.7, 0.25, -0.5), sun_col=(2.1, 1.8, 1.4),
                             glow_col="#ffd8a0", clouds=0.3, fog_dist=700.0, fog_col="#c8d0d0"),
                    sun=(1.8, 1.6, 1.3), amb=(0.45, 0.5, 0.58), warm=(1.0, 1.0, 1.02), exposure=1.0),
    "dusk": dict(sky=dict(zenith="#1a2448", horizon="#c86a50", sun_dir=(-0.85, 0.05, 0.3), sun_col=(2.2, 1.0, 0.6),
                          glow_col="#ff6a38", clouds=0.55, fog_dist=1100.0, fog_col="#8a5a60"),
                 sun=(1.6, 0.85, 0.55), amb=(0.26, 0.26, 0.4), warm=(1.05, 0.96, 0.95), exposure=1.05),
    "storm": dict(sky=dict(zenith="#262c38", horizon="#7a6a60", sun_dir=(-0.7, 0.12, 0.6), sun_col=(1.6, 1.0, 0.7),
                           glow_col="#c87848", clouds=0.85, fog_dist=800.0, fog_col="#5a5a60"),
                  sun=(1.1, 0.8, 0.6), amb=(0.3, 0.32, 0.38), warm=(1.0, 0.98, 1.0), exposure=1.1),
    "night": dict(sky=dict(zenith="#050a1c", horizon="#1c2c4a", sun_dir=(0.5, 0.45, 0.6), sun_col=(0.9, 1.0, 1.3),
                           glow_col="#3a5a8a", clouds=0.25, fog_dist=1200.0, fog_col="#18243a", night=True, stars=True),
                  sun=(0.32, 0.4, 0.62), amb=(0.07, 0.09, 0.16), warm=(0.95, 1.0, 1.12), exposure=1.4),
    "indoor": dict(sky=dict(zenith="#050303", horizon="#1a0c08", sun_dir=(0.2, 0.9, 0.3), sun_col=(0.0, 0.0, 0.0),
                            glow_col="#3a1408", clouds=0.0, fog_dist=260.0, fog_col="#2a1008", indoor=True),
                   sun=(0.55, 0.3, 0.2), amb=(0.16, 0.08, 0.06), warm=(1.05, 0.95, 0.9), exposure=1.3),
}

BACKGROUNDS = [
    ("login/01.jpg", LOGIN_SIZE, "zone_021", "plaza", 230, 60, -2.4, "golden"),
    ("login/02.jpg", LOGIN_SIZE, "zone_001", "karus_hold", 420, 90, 0.8, "dusk"),
    ("login/03.jpg", LOGIN_SIZE, "zone_002", "elmorad_keep", 420, 80, -2.3, "morning"),
    ("login/04.jpg", LOGIN_SIZE, "zone_011", "frost_citadel", 300, 70, 1.6, "night"),
    ("login/05.jpg", LOGIN_SIZE, "zone_030", "delos_castle", 320, 70, 3.1, "golden"),
    ("login/06.jpg", LOGIN_SIZE, "zone_071", "broken_fortress", 520, 90, 0.7, "storm"),
    ("login/07.jpg", LOGIN_SIZE, "zone_072", "stone_circle", 260, 50, 2.3, "morning"),
    ("login/08.jpg", LOGIN_SIZE, "zone_073", "ridge_fort", 300, 60, -1.6, "night"),
    ("loading/01.jpg", LOGIN_SIZE, "zone_021", "bridge_north", 200, 40, -1.2, "noon"),
    ("loading/02.jpg", LOGIN_SIZE, "zone_002", "moon_shrine", 380, 70, 0.4, "golden"),
    ("loading/03.jpg", LOGIN_SIZE, "zone_001", "canyon_post", 380, 80, 2.2, "dusk"),
    ("loading/04.jpg", LOGIN_SIZE, "zone_011", "karus_camp", 260, 50, 1.9, "night"),
    ("nation_select.jpg", WIDE_SIZE, "zone_061", "war_monument", 380, 90, 0.78, "dusk"),
    ("closing.jpg", CLOSING_SIZE, "zone_021", "plaza", 260, 70, 0.6, "night"),
    ("launcher.png", WIDE_SIZE, "zone_030", "delos_castle", 360, 80, -2.8, "golden"),
    ("splash.png", WIDE_SIZE, "zone_021", "plaza", 320, 90, 2.0, "dusk"),
]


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


def terrain_folder(root, stem):
    return Path(root) / stem


def has_terrain(root, stem):
    return (terrain_folder(root, stem) / "heightmap.png").exists()


_cache = {}


def terrain(root, zone, time_name):
    key = (str(root), zone["stem"], time_name)
    if key in _cache:
        return _cache[key]
    t = tr.Terrain(terrain_folder(root, zone["stem"]), zone)
    conf = TIMES["indoor" if t.indoor else time_name]
    s = conf["sky"]
    t.light(s["sun_dir"], conf["sun"], conf["amb"])
    _cache.clear()
    _cache[key] = t
    return t


def emissive_map(t, zone, time_name):
    if time_name not in ("night", "dusk") and not t.indoor:
        return None
    em = np.zeros((t.n2, t.n2, 3), np.float32)
    warm = np.array([1.2, 0.62, 0.24], np.float32) * (0.5 if time_name == "night" else 0.18)
    rng = np.random.default_rng(8)
    points = list(t.lights)
    for f in zone["features"]:
        if f["kind"] in ("town", "castle_town", "castle", "camp") and "radiusM" in f:
            cx, cz = f["center"]
            r = f["radiusM"]
            for _ in range(int(r * 0.6)):
                a, d = rng.uniform(0, 2 * math.pi), r * math.sqrt(rng.uniform(0, 1))
                points.append((cx + math.cos(a) * d, cz + math.sin(a) * d))
    yy, xx = np.mgrid[0:t.n2, 0:t.n2].astype(np.float32)
    for x, z in points:
        gx, gz = x / t.res, z / t.res
        r = 2.2 / t.res * 2
        x0, x1 = int(max(0, gx - r * 3)), int(min(t.n2, gx + r * 3))
        z0, z1 = int(max(0, gz - r * 3)), int(min(t.n2, gz + r * 3))
        if x1 <= x0 or z1 <= z0:
            continue
        d2 = (xx[z0:z1, x0:x1] - gx) ** 2 + (yy[z0:z1, x0:x1] - gz) ** 2
        em[z0:z1, x0:x1] += warm * np.exp(-d2 / (r * r))[..., None]
    if t.indoor:
        lava = (t.gh < np.percentile(t.gh, 6)).astype(np.float32)
        em += np.array([2.2, 0.7, 0.15], np.float32) * lava[..., None]
    return em


def camera_for(t, center, distance, height, angle):
    cx, cz = center
    x = cx + math.sin(angle) * distance
    z = cz + math.cos(angle) * distance
    x = min(max(x, 8.0), t.extent - 8.0)
    z = min(max(z, 8.0), t.extent - 8.0)
    ground = t.height_at(x, z)
    water = max(ground, float(tr.bilinear(t.gwater, np.array([x / t.res]), np.array([z / t.res]))[0]))
    ty = t.height_at(cx, cz) + height * 0.25
    cy = water + height
    for _ in range(40):
        if clear_view(t, (x, cy, z), (cx, ty, cz)):
            break
        cy += height * 0.25
    return (x, cy, z), (cx, ty, cz)


def clear_view(t, cam, target, samples=64):
    for k in range(4, samples):
        f = k / samples
        px = cam[0] + (target[0] - cam[0]) * f
        pz = cam[2] + (target[2] - cam[2]) * f
        py = cam[1] + (target[1] - cam[1]) * f
        top = float(tr.bilinear(t.top, np.array([px / t.res]), np.array([pz / t.res]))[0])
        if top > py - 4.0:
            return False
    return True


def render_shot(t, zone, time_name, center, distance, height, angle, size, supersample=2, fov=58.0):
    conf = TIMES["indoor" if t.indoor else time_name]
    sky = tr.Sky(**conf["sky"])
    cam, target = camera_for(t, center, distance, height, angle)
    w, h = size[0] * supersample // 2, size[1] * supersample // 2
    img = tr.render_view(t, sky, cam, target, w, h, fov=fov, emissive=emissive_map(t, zone, time_name),
                         exposure=conf["exposure"])
    srgb = tr.grade(img, warm=conf["warm"])
    return tr.to_image(srgb, size)


def feature_center(zone, name):
    for f in zone["features"]:
        if f["name"] == name:
            return f["center"]
    return [zone["sizeM"] / 2, zone["sizeM"] / 2]


def run(step, repo, terrain_root, out_root, save_png, preview):
    repo = Path(repo)
    design = load_design(repo)
    troot = Path(terrain_root) if terrain_root else repo / "Client" / "assets" / "terrain"
    oroot = Path(out_root) if out_root else repo / "Client" / "assets"
    if step == "warps":
        warps(design, troot, oroot, save_png, preview)
    elif step == "minimaps":
        minimaps(design, troot, oroot, preview)
    elif step == "backgrounds":
        backgrounds(design, troot, oroot, preview)


def warps(design, troot, oroot, save_png, preview):
    out = oroot / "original" / "warp"
    out.mkdir(parents=True, exist_ok=True)
    table = warp_table(design)
    body = json.dumps(dict(sorted(table.items(), key=lambda kv: int(kv[0]))), indent=1, ensure_ascii=False)
    (out / "warps.json").write_text(body + "\n", encoding="utf-8", newline="\n")
    (out / "warps.json.import").write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8", newline="\n")
    rendered, skipped = set(), set()
    for e in warp_entries(design):
        dest = e["dest"]
        arrival = e["target"].get("arrival", "default")
        stem = image_stem(dest, arrival)
        if stem in rendered:
            continue
        if not has_terrain(troot, dest["stem"]):
            skipped.add(dest["stem"])
            continue
        t = terrain(troot, dest, "golden")
        ax, az = arrival_point(dest, arrival)
        angle = (hash_angle(stem) % 628) / 100.0
        img = render_shot(t, dest, "golden", (ax, az), 140, 38, angle, WARP_SIZE, supersample=4, fov=50.0)
        save_png(img, out / f"{stem}.png")
        rendered.add(stem)
    print(f"warps: {len(table)} entries, {len(rendered)} images" + (f", skipped (no terrain): {', '.join(sorted(skipped))}" if skipped else ""))


def hash_angle(text):
    return zlib.crc32(text.encode("utf-8"))


def minimaps(design, troot, oroot, preview):
    made, skipped = 0, []
    for zone in design["zones"]:
        stem = zone["stem"]
        if not has_terrain(troot, stem):
            skipped.append(stem)
            continue
        t = terrain(troot, zone, "noon")
        size = max(1024, min(2048, zone["sizeM"]))
        img = tr.minimap(t, size)
        out = oroot / "terrain" / stem / "minimap.webp"
        out.parent.mkdir(parents=True, exist_ok=True)
        img.save(out, "WEBP", quality=88, method=6)
        imp = Path(str(out) + ".import")
        if not imp.exists():
            imp.write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8", newline="\n")
        if preview:
            img.resize((512, 512)).save(preview / f"minimap_{stem}.png")
        made += 1
    print(f"minimaps: {made}" + (f", skipped (no terrain): {', '.join(skipped)}" if skipped else ""))


def backgrounds(design, troot, oroot, preview):
    by_stem = {z["stem"]: z for z in design["zones"]}
    made, skipped = 0, []
    for file, size, stem, feature, distance, height, angle, time_name in BACKGROUNDS:
        zone = by_stem[stem]
        if not has_terrain(troot, stem):
            skipped.append(file)
            continue
        t = terrain(troot, zone, time_name)
        img = render_shot(t, zone, time_name, feature_center(zone, feature), distance, height, angle, size)
        out = oroot / "backgrounds" / file
        out.parent.mkdir(parents=True, exist_ok=True)
        if out.suffix == ".jpg":
            img.save(out, "JPEG", quality=90, optimize=True, progressive=True)
        else:
            img.save(out, optimize=True)
        if preview:
            img.resize((size[0] // 3, size[1] // 3)).save(preview / f"bg_{file.replace('/', '_')}.png")
        made += 1
    print(f"backgrounds: {made}" + (f", skipped (no terrain): {', '.join(skipped)}" if skipped else ""))
