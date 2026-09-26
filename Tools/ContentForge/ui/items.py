"""Maps every curated catalog item to a visual family and renders one icon per family.

Families come from Tools/ContentForge/data/items_src.json (kind, class, style, tier, slot, role), never from names.
"""
import json
import re
from pathlib import Path

import armor
import misc
import weapons

CATALOG_FILES = ["Weapons", "Armor", "Shields", "Accessories", "Consumables", "Materials", "QuestItems", "System"]

WEAPON_KIND = {"sword1h": "sword", "sword2h": "greatsword", "dagger": "dagger", "bow": "bow", "mace": "mace",
               "club2h": "warhammer", "spear2h": "halberd"}
STAFF_ELEMENT = {"MageFire": "staff_fire", "MageArcane": "staff_ice"}
MAUL_GROUP = "149"

POTION_KIND = {"hp_potion": "HP", "mp_potion": "MP"}
BUFF_SCROLL = {"armor_scroll": "Armor", "attack_scroll": "Attack", "hp_scroll": "HP"}
UPGRADE_LEVEL = {"scroll_low": "low", "scroll_middle": "middle", "scroll_high": "high", "scroll_blessed": "blessed"}
SYSTEM_KIND = {"currency": "Gold bar", "scepter": "King scepter", "pickaxe": "Golden pickaxe",
               "fishing_rod": "Golden fishing rod", "bait": "Rainworm bait", "premium": "Premium pass"}

# Reagent class and the meaning of virtual/service ids come from the catalog's former Class/Use fields.
REAGENT_CLASS = {
    370001000: "Mage", 370002000: "Mage", 370003000: "Mage", 370004000: "Rogue", 370005000: "Rogue",
    370006000: "Rogue", 370007000: "Rogue", 379006000: "Priest", 379059000: "Warrior", 379060000: "Rogue",
    379061000: "Mage", 379062000: "Priest", 379063000: "Warrior", 379064000: "Rogue", 379065000: "Mage",
    379066000: "Priest", 379069000: "Mage", 379070000: "Mage", 389026000: "Priest", 389046000: "Priest",
}
SYSTEM_USE = {
    900000000: "Gold", 900001000: "Experience", 900002000: "Quest count", 900003000: "Ladder point",
    900004000: "Random reward", 900005000: "Hunt", 900006000: "Job change", 900007000: "Skill",
    900008000: "Enemy kill count", 900009000: "Transport", 900010000: "Level up", 900011000: "War",
    900012000: "Chat", 900016000: "Premium experience", 810000000: "Quest virtual base",
    379090000: "Rename", 810890000: "Item seal stone", 811071000: "Emoticon skills",
}


def load_source(repo):
    return json.loads((Path(repo) / "Tools" / "ContentForge" / "data" / "items_src.json").read_text(encoding="utf-8-sig"))


def load_catalog_ids(repo):
    root = Path(repo) / "Server" / "LibreKO.Game" / "Seed" / "Catalog" / "Items"
    ids = []
    for name in CATALOG_FILES:
        ids.extend(e["Id"] for e in json.loads((root / f"{name}.json").read_text(encoding="utf-8-sig")))
    return ids


def expand(entry):
    if "ids" in entry:
        return list(entry["ids"])
    lo, hi = entry.get("plus", [0, 0])
    return [entry["base"] + p for p in range(lo, hi + 1)]


def weapon_kind(entry):
    kind = entry["kind"]
    if kind == "staff":
        return STAFF_ELEMENT[entry["style"]]
    if kind == "club2h" and str(expand(entry)[0]).startswith(MAUL_GROUP):
        return "maul"
    return WEAPON_KIND[kind]


def slug(text):
    return re.sub(r"[^a-z0-9]+", "_", text.lower()).strip("_")


def families(src):
    """Yields (item ids, family name, render spec) for every source entry."""
    for w in src["weapons"]:
        kind = weapon_kind(w)
        yield expand(w), f"w_{kind}_t{w['tier']}", ("weapon", kind, w["tier"])
    for s in src["shields"]:
        yield expand(s), f"w_shield_t{s['tier']}", ("weapon", "shield", s["tier"])
    for a in src["armor"]:
        for slot, piece in a["pieces"].items():
            yield (expand(piece), f"a_{a['class'].lower()}_{slot.lower()}_t{a['tier']}",
                   ("armor", a["class"], slot, a["tier"]))
    for a in src["accessories"]:
        yield ([a["id"]], f"acc_{a['slot'].lower()}_{a['role'].lower()}_t{a['tier']}",
               ("accessory", a["slot"], a["role"], a["tier"]))
    reagents = {}
    for c in src["consumables"]:
        k = c["kind"]
        if k in POTION_KIND:
            yield [c["id"]], f"c_potion_{POTION_KIND[k].lower()}_{c['rank']}", ("potion", POTION_KIND[k], c["rank"])
        elif k in BUFF_SCROLL:
            yield [c["id"]], f"c_scroll_{slug(BUFF_SCROLL[k])}", ("buff_scroll", BUFF_SCROLL[k])
        elif k == "town_scroll":
            yield [c["id"]], "c_scroll_town", ("town_scroll",)
        elif k == "arrow":
            yield [c["id"]], "c_arrow", ("arrow",)
        elif k == "reagent":
            cls = REAGENT_CLASS.get(c["id"], "Mage")
            i = reagents.get(cls, 0)
            reagents[cls] = i + 1
            yield [c["id"]], f"c_reagent_{cls.lower()}_{i}", ("reagent", cls, i)
        else:
            raise ValueError(f"unknown consumable kind {k}")
    for m in src["materials"]:
        k = m["kind"]
        if k in UPGRADE_LEVEL:
            yield [m["id"]], f"m_upgrade_{UPGRADE_LEVEL[k]}", ("upgrade", UPGRADE_LEVEL[k])
        elif k == "protection":
            yield [m["id"]], "m_trina", ("trina",)
        else:
            raise ValueError(f"unknown material kind {k}")
    for s in src["system"]:
        use = SYSTEM_USE.get(s["id"]) or SYSTEM_KIND.get(s["kind"])
        if use is None:
            raise ValueError(f"unknown system item {s['id']} ({s['kind']})")
        yield [s["id"]], f"s_{slug(use)}", ("system", use)
    roles = {}
    hues = len(misc.QUEST_HUES)
    for q in src["quest"]:
        role = q["role"]
        i = roles.get(role, 0)
        roles[role] = i + 1
        if role == "reward":
            yield [q["id"]], f"q_reward_{i % 16}", ("quest_reward", i % 16)
        elif role == "checked":
            yield [q["id"]], "q_letter", ("quest_letter", 0)
        elif role == "material":
            yield [q["id"]], f"q_material_{i % hues}", ("quest_material", i % hues)
        else:
            yield [q["id"]], f"q_bundle_{i % hues}", ("quest_required", i % hues)


def render(spec, seed):
    kind = spec[0]
    if kind == "weapon":
        return weapons.weapon_icon(spec[1], spec[2], seed)
    if kind == "armor":
        return armor.armor_icon(spec[1], spec[2], spec[3], seed)
    if kind == "accessory":
        return misc.accessory_icon(spec[1], spec[2], spec[3])
    if kind == "potion":
        return misc.potion_icon(spec[1], spec[2])
    if kind == "buff_scroll":
        return misc.buff_scroll_icon(spec[1])
    if kind == "town_scroll":
        return misc.town_scroll_icon()
    if kind == "arrow":
        return misc.arrow_icon()
    if kind == "reagent":
        return misc.reagent_icon(spec[1], spec[2])
    if kind == "upgrade":
        return misc.upgrade_scroll_icon(spec[1])
    if kind == "trina":
        return misc.trina_icon()
    if kind == "quest_reward":
        return misc.quest_reward_icon(spec[1])
    if kind == "quest_letter":
        return misc.quest_checked_icon(spec[1])
    if kind == "quest_material":
        return misc.quest_material_icon(spec[1])
    if kind == "quest_required":
        return misc.quest_required_icon(spec[1])
    if kind == "system":
        return misc.system_icon(spec[1])
    raise ValueError(spec)


def plan(repo):
    index = {}
    specs = {}
    for ids, name, spec in families(load_source(repo)):
        specs.setdefault(name, spec)
        for i in ids:
            index[str(i)] = f"{name}.png"
    missing = [i for i in load_catalog_ids(repo) if str(i) not in index]
    if missing:
        raise ValueError(f"catalog items without an icon family: {missing[:10]}")
    return index, specs
