"""Maps every curated catalog item to a visual family and renders one icon per family."""
import json
import re
from pathlib import Path

import armor
import misc
import weapons

CATALOG_FILES = ["Weapons", "Armor", "Shields", "Accessories", "Consumables", "Materials", "QuestItems", "System"]

UPGRADE_LEVEL = {"Low class": "low", "Middle class": "middle", "High class, +1 to +5": "high", "High class, blessed": "blessed"}


def load_catalog(repo):
    root = Path(repo) / "Server" / "LibreKO.Game" / "Seed" / "Catalog" / "Items"
    out = []
    for name in CATALOG_FILES:
        entries = json.loads((root / f"{name}.json").read_text(encoding="utf-8-sig"))
        out.extend((name, e) for e in entries)
    return out


def weapon_kind(style, item_id):
    group = str(item_id)
    if style == "WarriorDefence":
        return "sword"
    if style == "WarriorAttack":
        return "greataxe" if group.startswith("15") else "greatsword"
    if style == "RogueAssassin":
        return "bow" if group.startswith("16") else "dagger"
    if style == "MageFire":
        return "staff_fire"
    if style == "MageArcane":
        return "staff_ice"
    if style == "PriestHealer":
        return "mace"
    if style == "PriestBattle":
        return "maul" if group.startswith("149") else "warhammer"
    raise ValueError(f"unknown weapon style {style}")


def slug(text):
    return re.sub(r"[^a-z0-9]+", "_", text.lower()).strip("_")


def family_of(source, e, counters):
    if source == "Weapons":
        kind = weapon_kind(e["Style"], e["Id"])
        return f"w_{kind}_t{e['Tier']}", ("weapon", kind, e["Tier"])
    if source == "Shields":
        return f"w_shield_t{e['Tier']}", ("weapon", "shield", e["Tier"])
    if source == "Armor":
        return f"a_{e['Class'].lower()}_{e['Slot'].lower()}_t{e['Tier']}", ("armor", e["Class"], e["Slot"], e["Tier"])
    if source == "Accessories":
        return (f"acc_{e['Slot'].lower()}_{e['Role'].lower()}_{e['Grade'].lower()}",
                ("accessory", e["Slot"], e["Grade"], e["Role"], e["Tier"]))
    cls, use = e.get("Class", ""), e.get("Use", "")
    if cls in ("HP potion", "MP potion"):
        rank = int(use.split()[-1])
        kind = cls.split()[0]
        return f"c_potion_{kind.lower()}_{rank}", ("potion", kind, rank)
    if cls == "Buff scroll":
        return f"c_scroll_{slug(use)}", ("buff_scroll", use)
    if cls == "Town scroll":
        return "c_scroll_town", ("town_scroll",)
    if cls == "Arrow":
        return "c_arrow", ("arrow",)
    if cls == "Skill reagent":
        i = counters.setdefault(("reagent", use), 0)
        counters[("reagent", use)] = i + 1
        return f"c_reagent_{use.lower()}_{i}", ("reagent", use, i)
    if cls == "Upgrade scroll":
        level = UPGRADE_LEVEL[use]
        return f"m_upgrade_{level}", ("upgrade", level)
    if cls == "Upgrade protection":
        return "m_trina", ("trina",)
    if source == "QuestItems":
        key = ("quest", use)
        i = counters.setdefault(key, 0)
        counters[key] = i + 1
        if use == "Quest reward":
            return f"q_reward_{i % 16}", ("quest_reward", i % 16)
        if use == "Checked by quests":
            return "q_letter", ("quest_letter", 0)
        return f"q_bundle_{i % len(misc.QUEST_HUES)}", ("quest_required", i % len(misc.QUEST_HUES))
    if source == "System":
        return f"s_{slug(use)}", ("system", use)
    return "q_bundle_0", ("quest_required", 0)


def render(spec, seed):
    kind = spec[0]
    if kind == "weapon":
        return weapons.weapon_icon(spec[1], spec[2], seed)
    if kind == "armor":
        return armor.armor_icon(spec[1], spec[2], spec[3], seed)
    if kind == "accessory":
        return misc.accessory_icon(spec[1], spec[2], spec[3], spec[4])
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
    if kind == "quest_required":
        return misc.quest_required_icon(spec[1])
    if kind == "system":
        return misc.system_icon(spec[1])
    raise ValueError(spec)


def plan(repo):
    counters = {}
    index = {}
    families = {}
    for source, e in load_catalog(repo):
        name, spec = family_of(source, e, counters)
        index[str(e["Id"])] = f"{name}.png"
        families.setdefault(name, spec)
    return index, families
