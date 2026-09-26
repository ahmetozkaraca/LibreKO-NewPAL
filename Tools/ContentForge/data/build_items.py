"""Builds every item table from the authored source items_src.json.

Outputs (all deterministic, nothing is read from retail data):
  Server/LibreKO.Game/Seed/Data/Items.json            one row per item id, ItemData schema
  Server/LibreKO.Game/Seed/Data/ItemUpgradeRecipes.json, ItemUpgradeSettings.json, ItemUpgrades.json
  Server/LibreKO.Game/Seed/Data/SetItems.json, SellingGroupItems.json, MakeItemGroups.json, ItemOps.json
  Server/LibreKO.Game/Seed/Data/MiningFishingItems.json, MiningExchanges.json, AttendanceRewards.json
  Server/LibreKO.Game/Seed/Data/PremiumItems.json, PremiumItemExps.json
  Server/LibreKO.Game/Seed/Catalog/Items/*.json        the runtime catalog (ids, styles, tiers, names)
  Client/assets/original/data/items.json               the client item table
  Tools/ContentForge/data/shops.json, drop_groups.json shared ids for the NPC data
"""

import json
import re
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
SOURCE = HERE / "items_src.json"
SEED = REPO / "Server" / "LibreKO.Game" / "Seed" / "Data"
CATALOG = REPO / "Server" / "LibreKO.Game" / "Seed" / "Catalog" / "Items"
CLIENT = REPO / "Client" / "assets" / "original" / "data"

TIER_LEVEL = [0, 1, 10, 25, 40, 55, 65]
MAX_PLUS = 10
NOT_EQUIPPABLE = 99
UNTRADEABLE_RACE = 20
STANDARD_ITEM_TYPE = 5
SALE_FULL = 1
NO_JOB_GROUP = 255

CLASS_ID = {"All": 0, "Warrior": 1, "Rogue": 2, "Mage": 3, "Priest": 4, "Warrior/Priest": 0}
CLASS_ORDER = ["Warrior", "Rogue", "Mage", "Priest"]
ARMOR_KIND = {"Warrior": 210, "Rogue": 220, "Mage": 230, "Priest": 240}
ARMOR_SLOT = {"Pauldron": 5, "Pads": 6, "Helmet": 7, "Gloves": 8, "Boots": 9}
SET_MASK = {"Helmet": 2, "Pauldron": 16, "Pads": 512, "Gloves": 2048, "Boots": 4096}
ACCESSORY_KIND = {"Earring": 91, "Necklace": 92, "Ring": 93, "Belt": 94}
ACCESSORY_SLOT = {"Earring": 10, "Necklace": 11, "Ring": 12, "Belt": 14}

# kind: (ItemKind, slot, damage factor, delay, range in decimetres, weight, price factor)
WEAPON_KINDS = {
    "sword1h": (21, 0, 1.00, 110, 30, 90, 1.0),
    "sword2h": (22, 3, 1.40, 140, 35, 160, 1.3),
    "spear2h": (52, 3, 1.38, 140, 45, 150, 1.3),
    "club2h": (42, 3, 1.45, 150, 35, 190, 1.3),
    "dagger": (11, 0, 0.80, 95, 25, 50, 0.8),
    "bow": (70, 4, 1.25, 130, 200, 70, 1.2),
    "staff": (110, 3, 0.85, 150, 30, 80, 1.1),
    "mace": (181, 1, 0.95, 120, 30, 100, 1.0),
}
WEAPON_BASE_DAMAGE = [0, 14, 24, 38, 56, 78, 104]
WEAPON_PRICE = [0, 1000, 8000, 40000, 160000, 550000, 1600000]
WEAPON_STAT = [0, 0, 0, 2, 4, 6, 10]
WEAPON_ELEMENT = [0, 0, 0, 0, 6, 12, 20]
BOW_RANGE_PER_TIER = 10
BOW_ACCURACY = [0, 0, 1, 2, 3, 4, 5]

SHIELD_AC = [0, 8, 14, 22, 32, 44, 58]
SHIELD_PRICE = [0, 600, 5000, 25000, 100000, 350000, 1000000]
SHIELD_WEIGHT = [0, 100, 120, 140, 160, 180, 200]
SHIELD_RESIST = [0, 0, 0, 2, 4, 6, 9]

SET_AC = [0, 20, 45, 80, 125, 175, 240]
SET_PRICE = [0, 1500, 12000, 60000, 240000, 800000, 2400000]
ARMOR_CLASS_AC = {"Warrior": 1.0, "Priest": 0.85, "Rogue": 0.75, "Mage": 0.55}
ARMOR_CLASS_WEIGHT = {"Warrior": 60, "Priest": 45, "Rogue": 35, "Mage": 20}
PIECE_SHARE = {"Pauldron": 0.30, "Pads": 0.25, "Helmet": 0.17, "Gloves": 0.13, "Boots": 0.15}
PIECE_WEIGHT = {"Pauldron": 1.6, "Pads": 1.3, "Helmet": 0.9, "Gloves": 0.6, "Boots": 0.7}
PIECE_RESIST = [0, 0, 0, 1, 2, 4, 6]
PIECE_STAT = [0, 0, 0, 0, 1, 2, 3]
PIECE_EVASION = [0, 0, 0, 0, 1, 2, 3]

DURATION_WEAPON = 2500
DURATION_WEAPON_TIER = 900
DURATION_ARMOR = 2000
DURATION_ARMOR_TIER = 700
DURATION_SINGLE = 1
PLUS_PRICE_STEP = 0.6
PLUS_DAMAGE_STEP = 0.06
PLUS_AC_STEP = 0.05
NOTICE_PLUS = 7
NOTICE_TIER = 4

ACCESSORY_PRICE = {2: 20000, 4: 200000, 5: 700000}
ACCESSORY_POWER = {2: 1, 4: 2, 5: 3}

ITEM_CLASS = [0, 1, 1, 2, 2, 3, 3]
SCROLLS = {
    "scroll_low": {"class": 1, "grades": range(0, MAX_PLUS), "bonus": 0, "cost": 1},
    "scroll_middle": {"class": 2, "grades": range(0, MAX_PLUS), "bonus": 800, "cost": 3},
    "scroll_high": {"class": 3, "grades": range(0, 5), "bonus": 1500, "cost": 10},
    "scroll_blessed": {"class": 3, "grades": range(0, MAX_PLUS), "bonus": 1000, "cost": 20},
}
UPGRADE_RATE = [10000, 9000, 8000, 7000, 6000, 5000, 3500, 2500, 1500, 800]
UPGRADE_COST = [1000, 2000, 4000, 8000, 15000, 30000, 60000, 120000, 250000, 500000]
PROTECTION_BONUS = 1000
FULL_RATE = 10000

POTION_AMOUNT = {"hp_potion": [0, 120, 360, 900, 1800], "mp_potion": [0, 100, 300, 750, 1500]}
POTION_PRICE = {"hp_potion": [0, 40, 160, 600, 1500], "mp_potion": [0, 50, 190, 720, 1800]}
POTION_SKILL_BASE = {"hp_potion": 490010, "mp_potion": 490015}
SCROLL_SKILL = {"armor_scroll": 490101, "attack_scroll": 490102, "hp_scroll": 490103, "town_scroll": 490201}
SCROLL_EFFECT = {
    "armor_scroll": {"buffType": 2, "duration": 1800, "ac": 60},
    "attack_scroll": {"buffType": 4, "duration": 1800, "attack": 110},
    "hp_scroll": {"buffType": 1, "duration": 1800, "maxHp": 800},
}
CONSUMABLE_PRICE = {"armor_scroll": 3000, "attack_scroll": 5000, "hp_scroll": 4000, "town_scroll": 500, "arrow": 2,
                    "reagent": 100}
MATERIAL_PRICE = {"scroll_low": 2000, "scroll_middle": 20000, "scroll_high": 150000, "scroll_blessed": 600000,
                  "protection": 300000}
MATERIAL_DROP_PRICE = 90
KEEPSAKE_PRICE = 600
ARROW_KIND = 120
PICKAXE_KIND = 61
FISHING_ROD_KIND = 63
TWO_HANDED_SLOT = 3

PREMIUM_TYPE = 14
EXP_REWARD_ITEM = 900001000

FLAVOR = {
    "Recruit's": "Issued to fresh recruits of the watch", "Recruit": "Issued to fresh recruits of the watch",
    "Ironbound": "Banded with cold iron by village smiths", "Bastion": "Carried by the wardens of frontier forts",
    "Warbringer": "Made for veterans of long campaigns", "Dreadforge": "Hammered in a forge that never cools",
    "Titanfall": "Said to be cut from the bones of a fallen giant", "Cutpurse": "Favoured by alley thieves",
    "Nightfang": "Blackened so it never catches the moon", "Duskrunner": "Made for scouts who move at twilight",
    "Veilstalker": "Worn by hunters who are never seen", "Ghostwind": "Light as a breath of wind",
    "Eclipse": "Dark as the shadow of the sun", "Kindling": "Tipped with a coal that never goes out",
    "Cinder": "Charred black by its own heat", "Pyre": "Carved from the last log of a great pyre",
    "Blazecrown": "Crowned with a living flame", "Inferno": "Built around an ember from a volcano's heart",
    "Sunforge": "Its pages glow like a forge at noon", "Glimmer": "Set with a faintly glowing stone",
    "Moonwell": "Cut from a tree that drank from a moonlit well", "Runeglass": "Etched with runes that glitter like frost",
    "Frostlore": "Cold to the touch even in summer", "Aether": "It hums with the air between the stars",
    "Voidstar": "Its pages hold the dark between the stars", "Acolyte's": "Given to acolytes on their first day",
    "Acolyte": "Given to acolytes on their first day", "Dawnbell": "It rings softly at sunrise",
    "Lantern": "It glows with a steady, patient light", "Sanctum": "Blessed at the high altar",
    "Seraph": "Touched by a winged guardian", "Halo": "Circled by a ring of pale light",
    "Stonebreaker": "Heavy enough to crack field stones", "Oakcrusher": "Its head is a knot of ironwood",
    "Anvilfall": "Forged from a broken anvil", "Thunderstrike": "It rumbles when it lands",
    "Mountainheart": "Heavy as the heart of a mountain", "Skyrender": "Said to split storm clouds",
    "Doomknell": "Its blow rings like a funeral bell", "Apprentice": "Sewn for students of the arcane",
    "Emberweave": "Woven with threads that stay warm", "Runecloth": "Stitched with protective runes",
    "Frostsilk": "Spun from silk that never thaws", "Stormweave": "Crackles faintly in dry air",
    "Starwoven": "Woven from threads of starlight", "Pinewood": "A light buckler of pine and rawhide",
    "Oakheart": "Planks of old oak bound with iron", "Bulwark": "A tall kite shield with a steel rim",
    "Rampart": "A tower shield that covers a kneeling fighter", "Emberwall": "Its face stays warm in the coldest wind",
    "Starfall": "Forged from a fallen star",
}

KIND_TEXT = {
    "sword1h": "A one-handed sword that pairs with a shield or a second blade.",
    "sword2h": "A two-handed greatsword that trades speed for weight.",
    "spear2h": "A two-handed pike with a long reach.",
    "club2h": "A heavy two-handed maul for warriors and battle priests.",
    "dagger": "A light dagger, quick in either hand.",
    "bow": "A rogue's bow; it draws arrows from the pack.",
    "staff": "A focus that carries a mage's spells.",
    "mace": "A one-handed mace blessed for a priest's hand.",
}
CODEX_TEXT = "A spellbook that serves as a mage's focus."
PIECE_TEXT = {
    "Warrior": "Plate armour for a warrior.", "Rogue": "Supple armour for a rogue.",
    "Mage": "Enchanted cloth for a mage.", "Priest": "Blessed vestments for a priest.",
}
ACCESSORY_TEXT = {
    "Attack": "Sharpens the wearer: raises strength, dexterity, intelligence and magic power.",
    "Defence": "Hardens the wearer against harm.",
}
CONSUMABLE_TEXT = {
    "hp_potion": "Restores {amount} health at once.",
    "mp_potion": "Restores {amount} mana at once.",
    "armor_scroll": "Hardens your skin: defence rises by 60 for 30 minutes.",
    "attack_scroll": "Hones your weapon: attack rises by 10% for 30 minutes.",
    "hp_scroll": "Fills you with vigour: maximum health rises by 800 for 30 minutes.",
    "town_scroll": "Carries you back to your bind point.",
    "arrow": "A fletched arrow. Bows draw them from your pack.",
    "reagent": "An old spell component. Collectors and some quest givers still ask for it.",
}
MATERIAL_TEXT = {
    "scroll_low": "Tempers common gear by one grade at an anvil.",
    "scroll_middle": "Tempers common and fine gear by one grade at an anvil.",
    "scroll_high": "Tempers gear of any grade up to +5 at an anvil.",
    "scroll_blessed": "A blessed scroll that tempers gear of any grade, with better odds.",
    "protection": "Placed beside a tempering scroll, it steadies the hand and raises the odds.",
}
SYSTEM_TEXT = {
    "virtual": "A reward marker used by quests and events.",
    "currency": "A heavy ingot of gold, worth a fortune to any merchant.",
    "service": "A token that pays for a service in town.",
    "scepter": "The sceptre of the reigning monarch.",
    "pickaxe": "A gilded pickaxe that never wears out its welcome at a mine.",
    "fishing_rod": "A gilded rod that needs no bait.",
    "bait": "Bait for a fishing rod.",
    "premium": "A premium pass: bonus experience and drops for its holder's account.",
}
QUEST_TEXT = {
    "required": "Someone in the world is looking for this.",
    "reward": "A keepsake handed out for a job well done.",
    "checked": "Proof that a task was done. Keep it until asked.",
}

TOWN_GOODS = ["arrows", "town_scroll"]
SHOPS = [
    {"id": 190101, "name": "Plaza weaponsmith", "tiers": [1, 2], "sells": ["weapons", "shields"]},
    {"id": 190102, "name": "Plaza armourer", "tiers": [1, 2], "sells": ["armor", "accessories"]},
    {"id": 190103, "name": "Plaza apothecary", "ranks": [1, 2], "sells": ["potions", *TOWN_GOODS, "low_tempering",
                                                                         "gathering"]},
    {"id": 190111, "name": "Karus hold weaponsmith", "tiers": [3, 4], "sells": ["weapons", "shields"]},
    {"id": 190112, "name": "Karus hold armourer", "tiers": [3, 4], "sells": ["armor"]},
    {"id": 190113, "name": "Karus hold apothecary", "ranks": [1, 2, 3, 4],
     "sells": ["potions", *TOWN_GOODS, "buff_scrolls", "tempering"]},
    {"id": 190121, "name": "El Morad keep weaponsmith", "tiers": [3, 4], "sells": ["weapons", "shields"]},
    {"id": 190122, "name": "El Morad keep armourer", "tiers": [3, 4], "sells": ["armor"]},
    {"id": 190123, "name": "El Morad keep apothecary", "ranks": [1, 2, 3, 4],
     "sells": ["potions", *TOWN_GOODS, "buff_scrolls", "tempering"]},
    {"id": 190131, "name": "Camp sutler", "ranks": [3, 4], "sells": ["potions", *TOWN_GOODS, "buff_scrolls"]},
    {"id": 190141, "name": "Village trader", "ranks": [2, 3, 4], "sells": ["potions", *TOWN_GOODS, "buff_scrolls"]},
]
SHOP_TEMPERING = ["scroll_low", "scroll_middle", "protection"]
SHOP_LOW_TEMPERING = ["scroll_low"]
SHOP_LINE_SIZE = 200

DROP_GROUP_BASE = 1000
DROP_GROUP_TIER = 10
DROP_CATEGORIES = {1: "weapons", 2: "armor", 3: "shields", 4: "accessories", 5: "potions", 6: "tempering"}
DROP_ANY_GEAR = 0
TIER_POTION_RANK = [0, 1, 1, 2, 3, 4, 4]
TIER_TEMPERING = [None, ["scroll_low"], ["scroll_low"], ["scroll_middle"], ["scroll_middle"],
                  ["scroll_high", "protection"], ["scroll_high", "scroll_blessed", "protection"]]

ATTENDANCE_FIRST_DAY = 1
ATTENDANCE_LAST_DAY = 25
ATTENDANCE_FIRST_BONUS = 101


def load_source():
    return json.loads(SOURCE.read_text(encoding="utf-8"))


def family_ids(entry):
    if "ids" in entry:
        return list(enumerate(entry["ids"]))
    low, high = entry["plus"]
    return [(plus, entry["base"] + plus) for plus in range(low, high + 1)]


def plus_name(name, plus):
    return f"{name}(+{plus})" if plus > 0 else name


def flavor_of(name):
    words = name.split()
    for size in (2, 1):
        key = " ".join(words[:size])
        if key in FLAVOR:
            return FLAVOR[key]
    raise KeyError(f"no flavour for {name}")


def blank_item(item_id, name, description):
    return {
        "Num": item_id, "Name": name, "Description": description, "Extension": 0, "ItemPlusId": 0,
        "ItemAlteration": 0, "Kind": 0, "Slot": NOT_EQUIPPABLE, "Race": 0, "Class": 0, "Damage": 0,
        "MinDamage": 0, "MaxDamage": 0, "Delay": 0, "Range": 0, "Weight": 0, "Duration": DURATION_SINGLE,
        "BuyPrice": 0, "SellPrice": 0, "SellNpcType": 0, "SellNpcPrice": 0, "Ac": 0, "Countable": 0,
        "Effect1": 0, "Effect2": 0, "ReqLevel": 0, "ReqLevelMax": 0, "ReqRank": 0, "ReqTitle": 0,
        "ReqStr": 0, "ReqSta": 0, "ReqDex": 0, "ReqIntel": 0, "ReqCha": 0, "ItemType": 0, "Hitrate": 0,
        "Evasionrate": 0, "FireDamage": 0, "IceDamage": 0, "LightningDamage": 0, "PoisonDamage": 0,
        "HpDrain": 0, "MpDamage": 0, "MpDrain": 0, "MirrorDamage": 0, "Droprate": 0, "MaxHpB": 0,
        "MaxMpB": 0, "StrB": 0, "StaB": 0, "DexB": 0, "IntelB": 0, "ChaB": 0, "FireR": 0, "ColdR": 0,
        "LightningR": 0, "MagicR": 0, "PoisonR": 0, "CurseR": 0, "SellingGroup": 0, "DaggerAc": 0,
        "JamadarAc": 0, "SwordAc": 0, "AxeAc": 0, "MaceAc": 0, "SpearAc": 0, "BowAc": 0, "NpBuyPrice": 0,
        "Bound": 0, "Grade": 0, "DropNotice": 0, "UpgradeNotice": 0, "ItemClass": 0,
    }


def set_resist(item, amount, magic_extra=0):
    for key in ("FireR", "ColdR", "LightningR", "PoisonR", "CurseR"):
        item[key] = amount
    item["MagicR"] = amount + magic_extra


def gear_common(item, tier, plus):
    item["ReqLevel"] = TIER_LEVEL[tier]
    item["Grade"] = plus
    item["ItemClass"] = ITEM_CLASS[tier]
    item["UpgradeNotice"] = 1 if plus >= NOTICE_PLUS and tier >= NOTICE_TIER else 0


def price_with_plus(price, plus):
    return round(price * (1 + PLUS_PRICE_STEP * plus))


def attack_stat_field(cls):
    return {"Warrior": "StrB", "Rogue": "DexB", "Mage": "ChaB", "Priest": "IntelB"}.get(cls)


def weapon_items(entry):
    kind, slot, factor, delay, reach, weight, price_factor = WEAPON_KINDS[entry["kind"]]
    tier = entry["tier"]
    ids = family_ids(entry)
    text = CODEX_TEXT if entry["name"].endswith("Codex") else KIND_TEXT[entry["kind"]]
    upgradeable = len(ids) > 1
    for plus, item_id in ids:
        item = blank_item(item_id, plus_name(entry["name"], plus), f"{flavor_of(entry['name'])}. {text}")
        item.update({
            "Kind": kind, "Slot": slot, "Class": CLASS_ID[entry["class"]],
            "Damage": round(WEAPON_BASE_DAMAGE[tier] * factor * (1 + PLUS_DAMAGE_STEP * plus)) + plus,
            "Delay": delay, "Range": reach + (BOW_RANGE_PER_TIER * tier if entry["kind"] == "bow" else 0),
            "Weight": round(weight * (1 + 0.1 * (tier - 1))),
            "Duration": DURATION_WEAPON + DURATION_WEAPON_TIER * tier,
            "BuyPrice": price_with_plus(WEAPON_PRICE[tier] * price_factor, plus),
            "ItemType": STANDARD_ITEM_TYPE if upgradeable else 0,
        })
        gear_common(item, tier, plus)
        stat = attack_stat_field(entry["class"])
        if stat:
            item[stat] = WEAPON_STAT[tier]
        else:
            item["StrB"] = item["IntelB"] = WEAPON_STAT[tier]
        if entry["kind"] == "bow":
            item["Hitrate"] = BOW_ACCURACY[tier]
        if entry["style"] == "MageFire":
            item["FireDamage"] = WEAPON_ELEMENT[tier]
        elif entry["style"] == "MageArcane":
            item["IceDamage"] = WEAPON_ELEMENT[tier]
        yield plus, item


def shield_items(entry):
    tier = entry["tier"]
    ids = family_ids(entry)
    for plus, item_id in ids:
        item = blank_item(item_id, plus_name(entry["name"], plus),
                          f"{flavor_of(entry['name'])}. A shield any class can raise in its off hand.")
        ac = SHIELD_AC[tier]
        item.update({
            "Kind": 60, "Slot": 2, "Ac": round(ac * (1 + PLUS_AC_STEP * plus)) + plus // 2,
            "Weight": SHIELD_WEIGHT[tier], "Duration": DURATION_ARMOR + DURATION_ARMOR_TIER * tier,
            "BuyPrice": price_with_plus(SHIELD_PRICE[tier], plus),
            "ItemType": STANDARD_ITEM_TYPE if len(ids) > 1 else 0,
        })
        set_resist(item, SHIELD_RESIST[tier])
        gear_common(item, tier, plus)
        yield plus, item


def set_race(cls, tier):
    return 100 + (CLASS_ORDER.index(cls) + 1) * 10 + tier


def armor_items(entry, slot_name, ids_entry):
    cls, tier = entry["class"], entry["tier"]
    ids = family_ids(ids_entry)
    names = PIECE_NAMES[cls]
    name = f"{entry['set']} {names[slot_name]}"
    base_ac = SET_AC[tier] * ARMOR_CLASS_AC[cls] * PIECE_SHARE[slot_name]
    for plus, item_id in ids:
        item = blank_item(item_id, plus_name(name, plus), f"{flavor_of(name)}. {PIECE_TEXT[cls]}")
        item.update({
            "Kind": ARMOR_KIND[cls], "Slot": ARMOR_SLOT[slot_name], "Class": CLASS_ID[cls],
            "Race": set_race(cls, tier) if len(ids) > 1 else 0,
            "Ac": max(1, round(base_ac * (1 + PLUS_AC_STEP * plus)) + plus // 2),
            "Weight": round(ARMOR_CLASS_WEIGHT[cls] * PIECE_WEIGHT[slot_name] * (1 + 0.12 * (tier - 1))),
            "Duration": DURATION_ARMOR + DURATION_ARMOR_TIER * tier,
            "BuyPrice": price_with_plus(SET_PRICE[tier] * PIECE_SHARE[slot_name], plus),
            "ItemType": STANDARD_ITEM_TYPE if len(ids) > 1 else 0,
        })
        set_resist(item, PIECE_RESIST[tier], PIECE_RESIST[tier] if cls in ("Mage", "Priest") else 0)
        stat = PIECE_STAT[tier]
        if slot_name in ("Pauldron", "Pads") and stat:
            if cls == "Warrior":
                item["StaB"] = stat
            elif cls == "Rogue":
                item["DexB"] = stat
            elif cls == "Mage":
                item["ChaB"] = stat
                item["MaxMpB"] = stat * 40
            else:
                item["IntelB"] = stat
                item["MaxMpB"] = stat * 30
        if cls == "Rogue":
            item["Evasionrate"] = PIECE_EVASION[tier]
        gear_common(item, tier, plus)
        yield plus, item


PIECE_NAMES = {
    "Warrior": {"Pauldron": "Cuirass", "Pads": "Legplates", "Helmet": "Helm", "Gloves": "Gauntlets", "Boots": "Sabatons"},
    "Rogue": {"Pauldron": "Jerkin", "Pads": "Leggings", "Helmet": "Hood", "Gloves": "Grips", "Boots": "Treads"},
    "Mage": {"Pauldron": "Robe", "Pads": "Breeches", "Helmet": "Cowl", "Gloves": "Gloves", "Boots": "Slippers"},
    "Priest": {"Pauldron": "Vestment", "Pads": "Kilt", "Helmet": "Mitre", "Gloves": "Handguards", "Boots": "Sandals"},
}


def accessory_item(entry):
    tier, role, slot = entry["tier"], entry["role"], entry["slot"]
    power = ACCESSORY_POWER[tier]
    item = blank_item(entry["id"], entry["name"], ACCESSORY_TEXT[role])
    item.update({
        "Kind": ACCESSORY_KIND[slot], "Slot": ACCESSORY_SLOT[slot], "Weight": 2, "Duration": 2000 + 500 * tier,
        "BuyPrice": ACCESSORY_PRICE[tier], "ReqLevel": TIER_LEVEL[tier],
    })
    if role == "Attack":
        for key in ("StrB", "DexB", "IntelB", "ChaB"):
            item[key] = 2 * power
        if slot == "Necklace":
            item["Hitrate"] = power
        if slot == "Belt":
            item["MaxMpB"] = 40 * power
    elif slot == "Earring":
        item["StaB"] = 2 * power
        item["MaxHpB"] = 60 * power
    elif slot == "Necklace":
        set_resist(item, 10 * power)
    elif slot == "Ring":
        item["Ac"] = 5 * power
        item["MaxHpB"] = 40 * power
    else:
        item["StaB"] = 2 * power
        item["MaxMpB"] = 50 * power
    return item


def consumable_item(entry):
    kind = entry["kind"]
    item = blank_item(entry["id"], entry["name"], "")
    item["Countable"] = 1
    if kind in POTION_AMOUNT:
        rank = entry["rank"]
        item["Description"] = CONSUMABLE_TEXT[kind].format(amount=POTION_AMOUNT[kind][rank])
        item["BuyPrice"] = POTION_PRICE[kind][rank]
        item["Effect1"] = POTION_SKILL_BASE[kind] + rank
        item["Weight"] = 1
        return item
    item["Description"] = CONSUMABLE_TEXT[kind]
    item["BuyPrice"] = CONSUMABLE_PRICE[kind]
    item["Weight"] = 1
    if kind in SCROLL_SKILL:
        item["Effect1"] = SCROLL_SKILL[kind]
    if kind == "arrow":
        item["Kind"] = ARROW_KIND
        item["Weight"] = 0
    return item


def material_item(entry):
    item = blank_item(entry["id"], entry["name"], MATERIAL_TEXT[entry["kind"]])
    item.update({"Countable": 1, "Weight": 1, "BuyPrice": MATERIAL_PRICE[entry["kind"]]})
    return item


def system_item(entry):
    kind = entry["kind"]
    item = blank_item(entry["id"], entry["name"], SYSTEM_TEXT[kind])
    if kind == "virtual":
        item["Countable"] = 1
    elif kind == "currency":
        item.update({"Countable": 1, "Weight": 1, "BuyPrice": 1000000, "SellPrice": SALE_FULL})
    elif kind == "service":
        item.update({"Countable": 1, "Weight": 1, "BuyPrice": 50000})
    elif kind == "scepter":
        item.update({"Race": UNTRADEABLE_RACE, "Weight": 10})
    elif kind in ("pickaxe", "fishing_rod"):
        item.update({"Kind": PICKAXE_KIND if kind == "pickaxe" else FISHING_ROD_KIND, "Slot": TWO_HANDED_SLOT,
                     "Weight": 150, "Duration": 5000, "BuyPrice": 500000, "Damage": 3, "Delay": 150, "Range": 30})
    elif kind == "bait":
        item.update({"Countable": 1, "BuyPrice": 10})
    return item


def quest_item(entry):
    role = entry["role"]
    item = blank_item(entry["id"], entry["name"], entry.get("description", QUEST_TEXT.get(role, "")))
    item.update({"Countable": 1, "Weight": 1})
    if role == "required":
        item["Race"] = UNTRADEABLE_RACE
    else:
        item["BuyPrice"] = MATERIAL_DROP_PRICE if role == "material" else KEEPSAKE_PRICE
    return item


def build_items(src):
    items = {}
    catalog = {name: [] for name in
               ("Weapons", "Shields", "Armor", "Accessories", "Consumables", "Materials", "QuestItems", "System")}
    families = []

    def add(item):
        if item["Num"] in items:
            raise ValueError(f"item {item['Num']} defined twice")
        items[item["Num"]] = item

    for entry in src["weapons"]:
        chain = []
        for plus, item in weapon_items(entry):
            add(item)
            chain.append(item["Num"])
            row = {"Id": item["Num"], "Style": entry["style"]}
            if entry.get("shared"):
                row["SharedStyle"] = entry["shared"]
            row.update({"Tier": entry["tier"], "Name": item["Name"], "Class": entry["class"], "Plus": plus})
            catalog["Weapons"].append(row)
        families.append({"kind": "weapon", "tier": entry["tier"], "ids": chain, "entry": entry})

    for entry in src["shields"]:
        chain = []
        for plus, item in shield_items(entry):
            add(item)
            chain.append(item["Num"])
            catalog["Shields"].append({"Id": item["Num"], "Tier": entry["tier"], "Name": item["Name"], "Class": "All",
                                       "Plus": plus})
        families.append({"kind": "shield", "tier": entry["tier"], "ids": chain, "entry": entry})

    for entry in src["armor"]:
        for slot_name, ids_entry in entry["pieces"].items():
            chain = []
            for plus, item in armor_items(entry, slot_name, ids_entry):
                add(item)
                chain.append(item["Num"])
                catalog["Armor"].append({"Id": item["Num"], "Tier": entry["tier"], "Name": item["Name"],
                                         "Class": entry["class"], "Slot": slot_name, "Plus": plus})
            families.append({"kind": "armor", "tier": entry["tier"], "ids": chain, "entry": entry, "slot": slot_name})

    for entry in src["accessories"]:
        item = accessory_item(entry)
        add(item)
        catalog["Accessories"].append({"Id": item["Num"], "Tier": entry["tier"], "Name": item["Name"], "Class": "All",
                                       "Slot": entry["slot"], "Role": entry["role"]})

    for entry in src["consumables"]:
        item = consumable_item(entry)
        add(item)
        catalog["Consumables"].append({"Id": item["Num"], "Name": item["Name"], "Use": entry["kind"]})

    for entry in src["materials"]:
        item = material_item(entry)
        add(item)
        catalog["Materials"].append({"Id": item["Num"], "Name": item["Name"], "Use": entry["kind"]})

    for entry in src["system"]:
        item = system_item(entry)
        add(item)
        catalog["System"].append({"Id": item["Num"], "Name": item["Name"], "Use": entry["kind"]})

    for entry in src["quest"]:
        item = quest_item(entry)
        add(item)
        catalog["QuestItems"].append({"Id": item["Num"], "Name": item["Name"], "Use": entry["role"]})

    return items, catalog, families


def material_ids(src):
    return {entry["kind"]: entry["id"] for entry in src["materials"]}


def build_upgrades(src, items, families):
    materials = material_ids(src)
    recipes = []
    for family in families:
        chain = family["ids"]
        if len(chain) <= 1:
            continue
        item_class = ITEM_CLASS[family["tier"]]
        for grade in range(len(chain) - 1):
            origin, target = chain[grade], chain[grade + 1]
            for scroll, rule in SCROLLS.items():
                if rule["class"] < item_class or grade not in rule["grades"]:
                    continue
                recipes.append({
                    "Index": len(recipes) + 1, "Note": items[origin]["Name"], "OriginNumber": origin,
                    "NewItemNote": items[target]["Name"], "NewNumber": target,
                    "RequiredItem": materials[scroll], "Grade": grade + 1,
                })

    settings = []
    for scroll, rule in SCROLLS.items():
        for grade in rule["grades"]:
            for protection in (0, materials["protection"]):
                rate = min(FULL_RATE, UPGRADE_RATE[grade] + rule["bonus"] + (PROTECTION_BONUS if protection else 0))
                settings.append({
                    "Index": len(settings) + 1, "ReqItem1": materials[scroll], "ReqItem2": protection,
                    "ItemType": STANDARD_ITEM_TYPE, "ItemRate": 0, "ItemGrade": grade,
                    "ReqNoah": UPGRADE_COST[grade] * rule["cost"], "SuccessRate": rate, "Status": 1,
                })
    return recipes, settings


def build_sets(src):
    rows = []
    stat_field = {"Warrior": "StrengthBonus", "Rogue": "DexterityBonus", "Mage": "CharismaBonus",
                  "Priest": "IntelBonus"}
    slots = list(SET_MASK)
    for entry in src["armor"]:
        cls, tier = entry["class"], entry["tier"]
        if all(len(family_ids(ids)) <= 1 for ids in entry["pieces"].values()):
            continue
        race = set_race(cls, tier)
        for mask in range(1, 1 << len(slots)):
            chosen = [slots[i] for i in range(len(slots)) if mask & (1 << i)]
            count = len(chosen)
            if count < 3:
                continue
            row = {key: 0 for key in (
                "HPBonus", "MPBonus", "StrengthBonus", "StaminaBonus", "DexterityBonus", "IntelBonus",
                "CharismaBonus", "FlameResistance", "GlacierResistance", "LightningResistance", "PoisonResistance",
                "MagicResistance", "CurseResistance", "XPBonusPercent", "CoinBonusPercent", "APBonusPercent",
                "APBonusClassType", "APBonusClassPercent", "ACBonus", "ACBonusClassType", "ACBonusClassPercent",
                "MaxWeightBonus", "NPBonus")}
            row["APBonusClassType"] = NO_JOB_GROUP
            row["ACBonusClassType"] = NO_JOB_GROUP
            hp = {3: 40, 4: 70, 5: 110}[count] * tier
            resist = {3: 2, 4: 3, 5: 5}[count] * tier
            row["HPBonus"] = hp
            for key in ("FlameResistance", "GlacierResistance", "LightningResistance", "PoisonResistance",
                        "MagicResistance", "CurseResistance"):
                row[key] = resist
            if count >= 4:
                row[stat_field[cls]] = tier * (count - 3)
            if count == 5:
                row["ACBonus"] = 4 * tier
                row["MaxWeightBonus"] = 50 * tier
            if cls in ("Mage", "Priest"):
                row["MPBonus"] = hp // 2
            rows.append({"SetIndex": race * 10000 + sum(SET_MASK[s] for s in chosen), **row})
    rows.sort(key=lambda row: row["SetIndex"])
    return rows


def plain(families, kind, tiers):
    return [f["ids"][0] for f in families if f["kind"] == kind and f["tier"] in tiers]


def build_shops(src, families):
    materials = material_ids(src)
    consumables = src["consumables"]
    lists = {
        "buff_scrolls": [c["id"] for c in consumables if c["kind"] in SCROLL_EFFECT],
        "town_scroll": [c["id"] for c in consumables if c["kind"] == "town_scroll"],
        "arrows": [c["id"] for c in consumables if c["kind"] == "arrow"],
        "tempering": [materials[k] for k in SHOP_TEMPERING],
        "low_tempering": [materials[k] for k in SHOP_LOW_TEMPERING],
        "gathering": [s["id"] for s in src["system"] if s["kind"] in ("pickaxe", "fishing_rod", "bait")],
    }
    rows = []
    doc = []
    for shop in SHOPS:
        tiers = set(shop.get("tiers", []))
        stock = []
        for what in shop["sells"]:
            if what == "weapons":
                stock += plain(families, "weapon", tiers)
            elif what == "shields":
                stock += plain(families, "shield", tiers)
            elif what == "armor":
                stock += plain(families, "armor", tiers)
            elif what == "accessories":
                stock += [a["id"] for a in src["accessories"] if a["tier"] in tiers]
            elif what == "potions":
                stock += [c["id"] for rank in shop["ranks"] for c in consumables
                          if c["kind"] in POTION_AMOUNT and c["rank"] == rank]
            else:
                stock += lists[what]
        for position, item_id in enumerate(stock):
            rows.append({"SellingGroup": shop["id"], "Line": position // SHOP_LINE_SIZE,
                         "Index": position % SHOP_LINE_SIZE, "ItemId": item_id})
        doc.append({"sellingGroup": shop["id"], "name": shop["name"], "items": stock})
    return rows, doc


def build_drop_groups(src, families):
    materials = material_ids(src)
    groups = []
    for tier in range(1, len(TIER_LEVEL)):
        content = {
            1: plain(families, "weapon", {tier}),
            2: plain(families, "armor", {tier}),
            3: plain(families, "shield", {tier}),
            4: [a["id"] for a in src["accessories"] if a["tier"] == tier],
            5: [c["id"] for c in src["consumables"]
                if c["kind"] in POTION_AMOUNT and c["rank"] == TIER_POTION_RANK[tier]],
            6: [materials[k] for k in TIER_TEMPERING[tier]],
        }
        gear = content[1] + content[2] + content[3] + content[4]
        base = DROP_GROUP_BASE + tier * DROP_GROUP_TIER
        groups.append({"group": base + DROP_ANY_GEAR, "tier": tier, "category": "gear", "items": gear})
        for category, ids in content.items():
            if ids:
                groups.append({"group": base + category, "tier": tier, "category": DROP_CATEGORIES[category],
                               "items": ids})
    rows = [{"GroupNum": g["group"], "Items": ",".join(str(i) for i in g["items"])} for g in groups]
    return rows, groups


def build_gathering(src):
    materials = material_ids(src)
    ids = {c["kind"] + str(c.get("rank", "")): c["id"] for c in src["consumables"]}
    quest = {q["name"]: q["id"] for q in src["quest"]}
    ore_a, ore_b = quest["Glittering Ore Chunk"], quest["Strange Ore Chunk"]
    pools = {
        0: [(EXP_REWARD_ITEM, 1, 5000), (ore_a, 1, 1500), (ore_b, 1, 800), (materials["scroll_low"], 1, 1200),
            (materials["scroll_middle"], 1, 300), (ids["hp_potion2"], 2, 1200)],
        1: [(EXP_REWARD_ITEM, 1, 5000), (ids["hp_potion1"], 3, 1800), (ids["mp_potion1"], 3, 1800),
            (ids["hp_potion3"], 1, 800), (materials["scroll_low"], 1, 600)],
    }
    rows = []
    for gather_type, pool in pools.items():
        for tool in (0, 1):
            for war in (0, 1, 2):
                for item_id, count, rate in pool:
                    bonus = 2 if tool == 1 and item_id != EXP_REWARD_ITEM else 1
                    rows.append({"Index": len(rows) + 1, "Type": gather_type, "WarStatus": war, "UseItemType": tool,
                                 "GiveItemNum": item_id, "GiveItemCount": count * bonus,
                                 "SuccessRate": rate + (500 if war == 2 and item_id != EXP_REWARD_ITEM else 0)})
    laurels = {q["name"]: q["id"] for q in src["quest"] if q["role"] == "reward"}
    exchanges = [
        (1, ore_a, laurels["Gold Laurel"], 3000), (1, ore_a, laurels["Silver Laurel"], 7000),
        (2, ore_b, laurels["Silver Laurel"], 4000), (2, ore_b, laurels["Bronze Laurel"], 6000),
    ]
    pitman_npc = 31511
    mining_exchanges = [
        {"Index": i + 1, "NpcId": pitman_npc, "GiveEffect": 1, "OreType": ore, "OriginItemNum": origin,
         "GiveItemNum": give, "GiveItemCount": 1, "SuccessRate": rate}
        for i, (ore, origin, give, rate) in enumerate(exchanges)
    ]
    return rows, mining_exchanges


def build_attendance(src):
    ids = {c["kind"] + str(c.get("rank", "")): c["id"] for c in src["consumables"]}
    materials = material_ids(src)
    week = [(ids["hp_potion2"], 10), (ids["mp_potion2"], 10), (ids["town_scroll"], 3), (ids["armor_scroll"], 1),
            (ids["attack_scroll"], 1), (materials["scroll_low"], 2), (ids["hp_scroll"], 1)]
    bonus = [(materials["scroll_middle"], 2), (materials["protection"], 1), (materials["scroll_blessed"], 1)]
    rows = [{"Slot": day, "ItemId": week[(day - 1) % len(week)][0], "ItemCount": week[(day - 1) % len(week)][1]}
            for day in range(ATTENDANCE_FIRST_DAY, ATTENDANCE_LAST_DAY + 1)]
    rows += [{"Slot": ATTENDANCE_FIRST_BONUS + i, "ItemId": item_id, "ItemCount": count}
             for i, (item_id, count) in enumerate(bonus)]
    return rows


def premium_tables():
    premium = [{"Type": PREMIUM_TYPE, "ExpRestorePercent": 2.0, "NoahPercent": 5, "DropPercent": 0,
                "BonusLoyalty": 0, "RepairDiscountPercent": 25, "ItemSellPercent": 10}]
    return premium, []


CLIENT_KEYS = [
    ("name", "Name"), ("desc", "Description"), ("kind", "Kind"), ("race", "Race"), ("slot", "Slot"),
    ("reqCls", "Class"), ("damage", "Damage"), ("delay", "Delay"), ("range", "Range"), ("weight", "Weight"),
    ("duration", "Duration"), ("buyPrice", "BuyPrice"), ("saleType", "SellPrice"), ("ac", "Ac"),
    ("countable", "Countable"), ("effect1", "Effect1"), ("effect2", "Effect2"), ("reqLevel", "ReqLevel"),
    ("reqLevelMax", "ReqLevelMax"), ("reqRank", "ReqRank"), ("reqTitle", "ReqTitle"), ("reqStr", "ReqStr"),
    ("reqSta", "ReqSta"), ("reqDex", "ReqDex"), ("reqInt", "ReqIntel"), ("reqCha", "ReqCha"),
    ("sellingGroup", "SellingGroup"), ("itemType", "ItemType"), ("grade", "Grade"), ("bound", "Bound"),
    ("maxHp", "MaxHpB"), ("maxMp", "MaxMpB"), ("str", "StrB"), ("sta", "StaB"), ("dex", "DexB"),
    ("int", "IntelB"), ("cha", "ChaB"), ("fireR", "FireR"), ("coldR", "ColdR"), ("lightningR", "LightningR"),
    ("magicR", "MagicR"), ("poisonR", "PoisonR"), ("curseR", "CurseR"), ("fireDamage", "FireDamage"),
    ("iceDamage", "IceDamage"), ("lightningDamage", "LightningDamage"), ("poisonDamage", "PoisonDamage"),
    ("hitrate", "Hitrate"), ("evasionrate", "Evasionrate"),
]
NO_EXTENSION_CATEGORY = -1


def client_items(items, attendance):
    out = {}
    for item_id in sorted(items):
        item = items[item_id]
        row = {key: item[field] for key, field in CLIENT_KEYS}
        row["cat"] = NO_EXTENSION_CATEGORY
        row["class"] = 0
        row["notice"] = item["UpgradeNotice"]
        out[str(item_id)] = row
    out["_attendance"] = {str(r["Slot"]): [r["ItemId"], r["ItemCount"]] for r in attendance}
    return out


def write_rows(path, rows):
    path.parent.mkdir(parents=True, exist_ok=True)
    text = "[\n" + ",\n".join("  " + json.dumps(row, ensure_ascii=False) for row in rows) + "\n]\n"
    path.write_text(text, encoding="utf-8", newline="\n")


def write_json(path, value, indent=None):
    path.parent.mkdir(parents=True, exist_ok=True)
    text = json.dumps(value, ensure_ascii=False, indent=indent, separators=None if indent else (",", ":"))
    if indent:
        text = re.sub(r"\[\s+([-\d,\s]+?)\s+\]", lambda m: "[" + ", ".join(m.group(1).split()).replace(",,", ",") + "]",
                      text)
    path.write_text(text + "\n", encoding="utf-8", newline="\n")


def item_skill_definitions(src):
    """Magic rows the item table points at; build_skills.py turns them into seed rows."""
    skills = []
    for entry in src["consumables"]:
        kind = entry["kind"]
        if kind in POTION_AMOUNT:
            rank = entry["rank"]
            skills.append({"id": POTION_SKILL_BASE[kind] + rank, "item": entry["id"], "name": entry["name"],
                           "description": CONSUMABLE_TEXT[kind].format(amount=POTION_AMOUNT[kind][rank]),
                           "kind": kind, "amount": POTION_AMOUNT[kind][rank]})
        elif kind in SCROLL_EFFECT:
            skills.append({"id": SCROLL_SKILL[kind], "item": entry["id"], "name": entry["name"],
                           "description": CONSUMABLE_TEXT[kind], "kind": kind, **SCROLL_EFFECT[kind]})
        elif kind == "town_scroll":
            skills.append({"id": SCROLL_SKILL[kind], "item": entry["id"], "name": entry["name"],
                           "description": CONSUMABLE_TEXT[kind], "kind": kind})
    return skills


def main():
    src = load_source()
    items, catalog, families = build_items(src)
    recipes, settings = build_upgrades(src, items, families)
    sets = build_sets(src)
    shop_rows, shop_doc = build_shops(src, families)
    group_rows, group_doc = build_drop_groups(src, families)
    gather_rows, mining_exchanges = build_gathering(src)
    attendance = build_attendance(src)
    premium, premium_exp = premium_tables()

    write_rows(SEED / "Items.json", [items[i] for i in sorted(items)])
    write_rows(SEED / "ItemUpgradeRecipes.json", recipes)
    write_rows(SEED / "ItemUpgradeSettings.json", settings)
    write_rows(SEED / "ItemUpgrades.json", [])
    write_rows(SEED / "SetItems.json", sets)
    write_rows(SEED / "SellingGroupItems.json", shop_rows)
    write_rows(SEED / "MakeItemGroups.json", group_rows)
    write_rows(SEED / "ItemOps.json", [])
    write_rows(SEED / "MiningFishingItems.json", gather_rows)
    write_rows(SEED / "MiningExchanges.json", mining_exchanges)
    write_rows(SEED / "AttendanceRewards.json", attendance)
    write_rows(SEED / "PremiumItems.json", premium)
    write_rows(SEED / "PremiumItemExps.json", premium_exp)
    for name, rows in catalog.items():
        write_rows(CATALOG / f"{name}.json", rows)
    write_json(CLIENT / "items.json", client_items(items, attendance))
    write_json(HERE / "shops.json", {"note": "Selling groups for merchant NPCs (NpcData.SellingGroup).",
                                     "shops": shop_doc}, indent=1)
    write_json(HERE / "drop_groups.json", {
        "note": "Drop pools for NpcItems: an ItemN below 100000000 names a group here. "
                "group = 1000 + tier * 10 + category; category 0 is any gear of the tier.",
        "tiers": [{"tier": t, "minLevel": TIER_LEVEL[t]} for t in range(1, len(TIER_LEVEL))],
        "groups": group_doc}, indent=1)
    print(f"items {len(items)}, recipes {len(recipes)}, settings {len(settings)}, sets {len(sets)}, "
          f"shop rows {len(shop_rows)}, drop groups {len(group_rows)}")


if __name__ == "__main__":
    main()
