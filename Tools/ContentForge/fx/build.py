"""Builds the original effect library and sky textures.

Run from the repository root: python Tools/ContentForge/fx/build.py [--previews DIR]
"""

import argparse
import json
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import ambient  # noqa: E402
import forge  # noqa: E402
import meshgen  # noqa: E402
import monsters  # noqa: E402
import named  # noqa: E402
import skillmap  # noqa: E402
import sky  # noqa: E402
import texgen  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
FX_DIR = os.path.join(REPO, "Client", "assets", "original", "fx")
TEX_DIR = os.path.join(FX_DIR, "tex")
MESH_DIR = os.path.join(FX_DIR, "mesh")
SKY_DIR = os.path.join(REPO, "Client", "assets", "original", "sky")
CATALOG = os.path.join(REPO, "Server", "LibreKO.Game", "Seed", "Catalog", "Skills.json")
CLIENT_SKILLS = os.path.join(REPO, "Client", "assets", "original", "data", "skills.json")
MONSTER_SKILLS = os.path.join(REPO, "Tools", "ContentForge", "data", "monster_skills.json")
KEEP_IMPORT = '[remap]\n\nimporter="keep"\n'


def clean(directory, extensions):
    os.makedirs(directory, exist_ok=True)
    for name in os.listdir(directory):
        if name.endswith(extensions):
            os.remove(os.path.join(directory, name))


def write_json(path, data, compact=False):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        if compact:
            json.dump(data, f, separators=(",", ":"))
        else:
            json.dump(data, f, indent=1)
        f.write("\n")


def write_png(path, rgba):
    Image.fromarray(texgen.to_u8(rgba), "RGBA").save(path, optimize=True)
    with open(path + ".import", "w", encoding="utf-8", newline="\n") as f:
        f.write(KEEP_IMPORT)


def build(previews):
    mapping = skillmap.build(CATALOG)
    mapping.update(monsters.build(MONSTER_SKILLS, CLIENT_SKILLS, set(mapping)))
    mapping = dict(sorted(mapping.items(), key=lambda kv: int(kv[0])))
    ids = named.build()
    ambient.build()

    clean(FX_DIR, (".json",))
    clean(TEX_DIR, (".png", ".import"))
    clean(MESH_DIR, (".json",))
    clean(SKY_DIR, (".png", ".import"))

    textures = {}
    for stem, make in sorted(forge.R.textures.items()):
        rgba = make()
        textures[stem] = rgba
        write_png(os.path.join(TEX_DIR, stem + ".png"), rgba)

    shapes = {}
    for stem, (geometry, tex, color) in sorted(forge.R.meshes.items()):
        shapes[stem] = meshgen.shape(meshgen.GEOMETRY[geometry](), tex, color)
        write_json(os.path.join(MESH_DIR, stem + ".json"), shapes[stem], compact=True)

    for name, definition in sorted(forge.R.effects.items()):
        write_json(os.path.join(FX_DIR, name + ".json"), definition)

    write_json(os.path.join(FX_DIR, "ids.json"), {str(k): v for k, v in sorted(ids.items())})
    write_json(os.path.join(FX_DIR, "skills.json"), mapping)
    write_png(os.path.join(SKY_DIR, "moon.png"), sky.moon())

    print(f"{len(forge.R.effects)} effects, {len(textures)} textures, {len(shapes)} meshes, {len(mapping)} skills")
    if previews:
        import preview
        os.makedirs(previews, exist_ok=True)
        textures["moon"] = sky.moon()
        preview.contact_sheets(textures, previews)
        render_previews(previews, textures, shapes, mapping)


def render_previews(out, textures, shapes, mapping):
    import preview
    effects = forge.R.effects
    groups = {
        "melee": ["o_strike_basic", "o_war_blade_slash_steel_1", "o_war_blade_cross_ember_5p", "o_war_blade_cross_fire_9p",
                  "o_rogue_thrust_wind_0", "o_rogue_claw_blood_9"],
        "magic": ["o_burn_0", "o_shock_9", "o_blast_9", "o_spearhit_9p" if "o_spearhit_9p" in effects else "o_spearhit_9"],
        "support": ["o_heal_minor", "o_heal_greater_9", "o_heal_revive_9p" if "o_heal_revive_9p" in effects else "o_heal_revive_5",
                    "o_dome_azure", "o_iceblock"],
        "named": ["damage0_1", "fire_sword_target0_1", "karu_levelup", "warp_el", "item_success", "item_fail"],
        "markers": ["target_pointer", "region_target_ka_wizard", "obj_mora_fx_qy1", "obj_mora_fx_ay1", "o_sleep", "o_gm_aura"],
        "ambient": list(ambient.NAMES),
        "casts": ["o_cast_fire_fire_2", "o_cast_heal_heal_0", "o_cast_curse_curse_1", "o_stealth", "o_gate", "o_blink"],
    }
    for group, names in groups.items():
        rows = [(n, 7.0) for n in names if n in effects]
        preview.frames_sheet(effects, rows, textures, shapes, os.path.join(out, f"fx_{group}.png"))
    buffs = [n for n in effects if n.startswith(("o_buff_", "o_curse_", "o_hexstrike_"))][:18]
    for k in range(0, len(buffs), 6):
        preview.frames_sheet(effects, [(n, 7.0) for n in buffs[k:k + 6]], textures, shapes,
                             os.path.join(out, f"fx_status_{k // 6}.png"), times=(0.15, 0.4, 0.8, 1.2))
    fields = [n for n in effects if n.startswith(("o_firefield", "o_frostfield", "o_fogfield", "o_meteor", "o_sanctuary", "o_frostring"))]
    preview.frames_sheet(effects, [(n, 30.0) for n in fields], textures, shapes, os.path.join(out, "fx_fields.png"),
                         times=(0.2, 0.6, 1.0, 1.6))
    mobs = ["o_mob_strike_t6", "o_mob_heavy_t6", "o_mob_thrown_t3", "o_mob_fire_bolt_t6", "o_mob_poison_bolt_t2",
            "o_mob_magic_bolt_t5", "o_mob_mend_t4", "o_potion_heal_3", "o_potion_azure_1", "o_scroll_earth_shield",
            "o_recall"]
    preview.frames_sheet(effects, [(n, 7.0) for n in mobs if n in effects], textures, shapes,
                         os.path.join(out, "fx_monsters.png"))
    bosses = sorted(n for n in effects if n.startswith("o_boss_") and n.endswith("_t6"))
    preview.frames_sheet(effects, [(n, 12.0) for n in bosses], textures, shapes, os.path.join(out, "fx_bosses.png"),
                         times=(0.1, 0.3, 0.6, 1.0))
    flights = [n for n in effects if n.startswith(("o_arrow_", "o_bolt_", "o_orb_", "o_spear_", "o_lob_"))][:8]
    preview.frames_sheet(effects, [(n, 4.0) for n in flights], textures, shapes, os.path.join(out, "fx_flights.png"),
                         times=(0.3, 0.6, 0.9, 1.2))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--previews", default="")
    args = parser.parse_args()
    np.seterr(all="ignore")
    build(args.previews)


if __name__ == "__main__":
    main()
