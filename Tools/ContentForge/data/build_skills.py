"""Builds the magic tables from the catalog skills, the monster skill set and the item skills.

Sources (all written for this project):
  Server/LibreKO.Game/Seed/Catalog/Skills.json   player skills: titles, texts and gameplay tuning
  monster_skills.py                              NPC skills, ids 800000-800999
  build_items.py (item_skill_definitions)        potions and scrolls, ids 490000-490999
Outputs:
  Server/LibreKO.Game/Seed/Data/Magic.json and MagicType1.json .. MagicType9.json
  Client/assets/original/data/skills.json

Player rows are shaped exactly as CatalogContentFilter reshapes them at load, so the seed alone is
already the tuned game and the filter changes nothing when it runs over it.
"""

import json
from pathlib import Path

import build_items
import monster_skills

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
SKILLS = REPO / "Server" / "LibreKO.Game" / "Seed" / "Catalog" / "Skills.json"
SEED = REPO / "Server" / "LibreKO.Game" / "Seed" / "Data"
CLIENT = REPO / "Client" / "assets" / "original" / "data"

MELEE, RANGED, OVER_TIME, BUFF, SPECIAL, TRANSFORM, AREA, WARP, STEALTH = range(1, 10)
NO_TYPE = 0
MORAL = {"Self": 1, "FriendWithMe": 2, "PartyAll": 6, "Enemy": 7, "AreaEnemy": 10, "AreaFriend": 11,
         "SelfArea": 13, "CorpseFriend": 25}
ATTRIBUTE = {"None": 0, "Fire": 1, "Cold": 2, "Lightning": 3, "Magic": 4, "Disease": 5, "Poison": 6}
NO_WEAPON_NEEDED = 9
ANY_WEAPON = 0
NEUTRAL = 100
PARTY_BUFF_RADIUS = 30
POISON_MARKER = -1
HEALTH = 1
MANA = 2
FULL_SUCCESS = 100
PRESENT = 1
UNSCALED_RANGE = 100
SINGLE_ARROW = 1
DISPEL_ON_ATTACK = 2
SEE_INVISIBLE = 3
SEE_INVISIBLE_PARTY = 4
PROVOKE = 1
RESURRECTION = 3
REMOVE_BUFF = 2
BIND_POINT = 1
SELF_TARGET = 1

BUFF_TYPE = {"HpMp": 1, "Ac": 2, "Damage": 4, "AttackSpeed": 5, "Speed": 6, "Blind": 21, "Freeze": 22,
             "ProhibitInvis": 26, "Stun": 47, "ReduceTarget": 151, "SilenceTarget": 152, "Frailty": 202,
             "Sunder": 203, "Hex": 204}

RANGE_MELEE = 0
RANGE_CLOSE_SPELL = 5
RANGE_FAR_SPELL = 25
RANGE_FIELD = 20
RANGE_SUPPORT = 20
RANGE_REVIVE = 10
CURSE_RANGE = {"Warrior": 5, "Rogue": 0, "Mage": 20, "Priest": 20, "All": 20}

EXTRA = {
    101001: {"kind": "strike", "hit": 70, "add": 10, "msp": 3, "recast": 10, "itemGroup": ANY_WEAPON},
    101002: {"kind": "speed", "speed": 150, "duration": 10, "msp": 10, "recast": 600},
    107705: {"kind": "first_aid", "amount": 60, "msp": 10, "recast": 150, "cast": 10},
    109015: {"kind": "warp", "msp": 0, "recast": 600, "cast": 30},
    105630: {"kind": "provoke", "msp": 20, "recast": 150, "range": 15},
    107715: {"kind": "sight", "radius": 20, "duration": 60, "msp": 15, "recast": 100},
    107735: {"kind": "sight_party", "radius": 20, "duration": 60, "msp": 30, "recast": 100},
}
REVIVE_EXP = {111733: 60, 111742: 70}
TYPE_FILES = {i: f"MagicType{i}.json" for i in range(1, 10)}


def magic_row(skill_id, name, description):
    return {
        "Id": skill_id, "EnName": name, "KrName": "", "Description": description, "Tier": 0, "BeforeAction": 0,
        "TargetAction": 0, "SelfEffect": 0, "FlyingEffect": 0, "TargetEffect": 0, "Moral": 0, "SkillLevel": 0,
        "Skill": 0, "Msp": 0, "Hp": 0, "Sp": 0, "ItemGroup": NO_WEAPON_NEEDED, "UseItem": 0, "CastTime": 0,
        "ReCastTime": 0, "SuccessRate": FULL_SUCCESS, "Type1": NO_TYPE, "Type2": NO_TYPE, "Range": 0, "Etc": 0,
        "UseStanding": 0, "SkillCheck": 0, "IceLightRate": 0,
    }


def type1_row(skill_id, hit, add):
    return {"Id": skill_id, "HitType": 0, "HitRate": FULL_SUCCESS, "Hit": hit, "AddDamage": add, "Delay": 0,
            "ComboType": 0, "ComboCount": 0, "ComboDamage": 0, "Range": 0}


def type2_row(skill_id, add, arrows):
    return {"Id": skill_id, "HitType": 0, "HitRate": FULL_SUCCESS, "AddDamage": add, "AddRange": UNSCALED_RANGE,
            "NeedArrow": arrows}


def type3_row(skill_id, direct=HEALTH, first=0, time=0, duration=0, attribute=0, radius=0):
    return {"Id": skill_id, "DirectType": direct, "FirstDamage": first, "TimeDamage": time, "Duration": duration,
            "Attribute": attribute, "Radius": radius}


def neutral_buff(skill_id):
    return {"Id": skill_id, "BuffType": 0, "Radius": 0, "Duration": 0, "AttackSpeed": NEUTRAL, "Speed": NEUTRAL,
            "Ac": 0, "AcPct": NEUTRAL, "Attack": NEUTRAL, "MagicAttack": NEUTRAL, "MaxHP": 0, "MaxHPPct": NEUTRAL,
            "MaxMP": 0, "MaxMPPct": NEUTRAL, "HitRate": NEUTRAL, "AvoidRate": NEUTRAL, "Str": 0, "Sta": 0, "Dex": 0,
            "Intel": 0, "Cha": 0, "FireR": 0, "ColdR": 0, "LightningR": 0, "MagicR": 0, "DiseaseR": 0,
            "PoisonR": 0, "ExpPct": NEUTRAL, "SpecialAmount": 0}


def set_all_resist(row, amount):
    for key in ("FireR", "ColdR", "LightningR", "MagicR", "DiseaseR", "PoisonR"):
        row[key] = amount


def curse_row(skill_id, curse):
    row = neutral_buff(skill_id)
    row["Duration"] = curse["Duration"]
    amount = curse.get("Amount", 0)
    remaining = NEUTRAL - amount
    kind = curse["Kind"]
    if kind == "Slow":
        row.update(BuffType=BUFF_TYPE["Speed"], Speed=remaining)
    elif kind == "Stun":
        row.update(BuffType=BUFF_TYPE["Stun"], Speed=0)
    elif kind == "Silence":
        row["BuffType"] = BUFF_TYPE["SilenceTarget"]
    elif kind == "ArmorBreak":
        row.update(BuffType=BUFF_TYPE["ReduceTarget"], AcPct=remaining)
    elif kind == "Weaken":
        row.update(BuffType=BUFF_TYPE["Damage"], Attack=remaining)
    elif kind == "Cripple":
        row.update(BuffType=BUFF_TYPE["AttackSpeed"], AttackSpeed=remaining)
    elif kind == "Root":
        row.update(BuffType=BUFF_TYPE["Freeze"], Speed=0)
    elif kind == "Mark":
        row.update(BuffType=BUFF_TYPE["ProhibitInvis"], SpecialAmount=amount)
    elif kind == "Blind":
        row.update(BuffType=BUFF_TYPE["Blind"], SpecialAmount=amount)
    elif kind == "Frailty":
        row.update(BuffType=BUFF_TYPE["Frailty"], SpecialAmount=amount)
    elif kind == "Sunder":
        row.update(BuffType=BUFF_TYPE["Sunder"], AcPct=remaining)
    elif kind == "Hex":
        row["BuffType"] = BUFF_TYPE["Hex"]
        set_all_resist(row, -amount)
    return row


def buff_row(skill_id, buff):
    row = neutral_buff(skill_id)
    row["BuffType"] = buff["BuffType"]
    row["Duration"] = buff["Duration"]
    for field, key in (("Ac", "Ac"), ("AcPct", "AcPct"), ("Attack", "Attack"), ("Str", "Str"), ("Dex", "Dex"),
                       ("Cha", "Cha"), ("Speed", "Speed"), ("AttackSpeed", "AttackSpeed"), ("Evasion", "AvoidRate")):
        if buff.get(field) is not None:
            row[key] = buff[field]
    for field in ("Lifesteal", "Shield", "Rescue", "Healing", "Guard", "ManaShield"):
        if buff.get(field) is not None:
            row["SpecialAmount"] = buff[field]
            break
    if buff.get("MaxHpPct") is not None:
        row["MaxHPPct"] = buff["MaxHpPct"]
    if buff.get("Party"):
        row["Radius"] = PARTY_BUFF_RADIUS
    if buff.get("Resist") is not None:
        set_all_resist(row, buff["Resist"])
    return row


def is_tuned(skill):
    return any(skill.get(k) is not None for k in
               ("Msp", "Cooldown", "Buff", "Strike", "Curse", "Dash", "Leap", "Stealth", "Heal", "Revive", "Spell",
                "Field", "Cast"))


def catalog_skill(skill):
    """Returns (magic row, {type number: type row}) for one catalog skill."""
    sid = skill["Id"]
    extra = EXTRA.get(sid, {})
    title = skill.get("Title") or skill.get("Name")
    magic = magic_row(sid, title, skill.get("Description") or "")
    magic["SkillLevel"] = skill["Requirement"]
    magic["TargetEffect"] = PRESENT
    rows = {}
    strike, curse, buff = skill.get("Strike"), skill.get("Curse"), skill.get("Buff")
    spell, field, heal = skill.get("Spell"), skill.get("Field"), skill.get("Heal")
    shoots = strike is not None and skill.get("Stance") == "Bow"
    steps = skill.get("Dash") is not None and curse is None
    casts = spell is not None or field is not None

    magic["Msp"] = skill.get("Msp", extra.get("msp", 5 + skill["Requirement"]))
    magic["ReCastTime"] = skill.get("Cooldown", extra.get("recast", 0))
    magic["ItemGroup"] = extra.get("itemGroup", NO_WEAPON_NEEDED)
    magic["CastTime"] = skill.get("Cast", extra.get("cast", 0))
    if steps or skill.get("Leap") is not None or (skill.get("Stealth") or {}).get("Vanish"):
        magic["CastTime"] = 0

    kind = extra.get("kind")
    if casts:
        magic["Type1"] = OVER_TIME
        rows[3] = type3_row(sid, duration=(field or {}).get("Duration", 0), radius=(field or {}).get("Radius", 0),
                            attribute=ATTRIBUTE[(spell or field).get("Element", "None")])
        if field and field.get("Curse"):
            rows[4] = curse_row(sid, field["Curse"])
    elif strike is not None and curse is not None:
        magic["Type1"] = RANGED if shoots else MELEE
        poison = curse["Kind"] == "Poison"
        magic["Type2"] = OVER_TIME if poison else BUFF
        if poison:
            rows[3] = type3_row(sid, time=POISON_MARKER, duration=curse["Duration"], attribute=ATTRIBUTE["Poison"])
        else:
            rows[4] = curse_row(sid, curse)
    elif buff is not None or curse is not None or steps or skill.get("Leap") is not None:
        magic["Type1"] = BUFF
        if buff is not None:
            rows[4] = buff_row(sid, buff)
        elif curse is not None:
            rows[4] = curse_row(sid, curse)
        else:
            rows[4] = neutral_buff(sid)
    elif skill.get("Stealth") is not None:
        magic["Type1"] = STEALTH
        rows[9] = stealth_row(sid, DISPEL_ON_ATTACK, skill["Stealth"]["Duration"], 0)
    elif heal is not None:
        magic["Type1"] = OVER_TIME
        rows[3] = type3_row(sid, time=heal["Percent"], duration=heal["Duration"], radius=heal.get("Radius", 0))
    elif skill.get("Revive") is not None:
        magic["Type1"] = SPECIAL
        rows[5] = {"Id": sid, "Type": RESURRECTION, "ExpRecover": REVIVE_EXP.get(sid, 0), "NeedStone": 0}
    elif skill.get("Cleanse"):
        magic["Type1"] = SPECIAL
        rows[5] = {"Id": sid, "Type": REMOVE_BUFF, "ExpRecover": 0, "NeedStone": 0}
    elif strike is not None:
        magic["Type1"] = RANGED if shoots else MELEE
    elif kind == "strike":
        magic["Type1"] = MELEE
        rows[1] = type1_row(sid, extra["hit"], extra["add"])
    elif kind == "speed":
        magic["Type1"] = BUFF
        row = neutral_buff(sid)
        row.update(BuffType=BUFF_TYPE["Speed"], Duration=extra["duration"], Speed=extra["speed"])
        rows[4] = row
    elif kind == "first_aid":
        magic["Type1"] = OVER_TIME
        rows[3] = type3_row(sid, first=extra["amount"])
    elif kind == "warp":
        magic["Type1"] = WARP
        rows[8] = {"Id": sid, "Target": SELF_TARGET, "Radius": 0, "WarpType": BIND_POINT, "ExpRecover": 0,
                   "KickDistance": 0}
    elif kind == "provoke":
        magic["Type1"] = AREA
        rows[7] = {"Id": sid, "ValidGroup": 0, "NationChange": 0, "MonsterNum": 0, "TargetChange": PROVOKE,
                   "StateChange": 0, "Radius": 0, "HitRate": FULL_SUCCESS, "Duration": 0, "Damage": 0, "Vision": 0,
                   "NeedItem": 0}
    elif kind in ("sight", "sight_party"):
        magic["Type1"] = STEALTH
        state = SEE_INVISIBLE if kind == "sight" else SEE_INVISIBLE_PARTY
        rows[9] = stealth_row(sid, state, extra["duration"], extra["radius"])
    else:
        raise ValueError(f"catalog skill {sid} has no effect to build")

    if strike is not None and not shoots:
        rows[1] = type1_row(sid, strike["Hit"], strike.get("TrueDamage", 0))
    if shoots:
        rows[2] = type2_row(sid, strike["Hit"], SINGLE_ARROW)
        magic["FlyingEffect"] = PRESENT
    if spell is not None and spell.get("Far"):
        magic["FlyingEffect"] = PRESENT

    magic["Moral"] = moral_of(skill, kind)
    magic["Range"] = skill.get("Dash") or range_of(skill, kind, extra)
    return magic, rows


def stealth_row(sid, state, duration, radius):
    return {"Id": sid, "ValidGroup": 0, "NationChange": 0, "MonsterNum": 0, "TargetChange": 0, "StateChange": state,
            "Radius": radius, "HitRate": FULL_SUCCESS, "Duration": duration, "AddDamage": 0, "Vision": 0,
            "NeedItem": 0}


def moral_of(skill, kind):
    field, heal, buff = skill.get("Field"), skill.get("Heal"), skill.get("Buff")
    steps = skill.get("Dash") is not None and skill.get("Curse") is None
    if field is not None:
        return MORAL["SelfArea"] if field.get("AroundCaster") else MORAL["AreaEnemy"]
    if skill.get("Curse") is not None or steps or skill.get("Spell") is not None:
        return MORAL["Enemy"]
    if heal is not None:
        return {"Ground": MORAL["AreaFriend"], "Party": MORAL["PartyAll"]}.get(heal.get("Shape"), MORAL["FriendWithMe"])
    if skill.get("Revive") is not None:
        return MORAL["CorpseFriend"]
    if buff is not None and buff.get("Party"):
        return MORAL["PartyAll"]
    if buff is not None and buff.get("Ally"):
        return MORAL["FriendWithMe"]
    if buff is not None or skill.get("Leap") is not None or skill.get("Stealth") is not None:
        return MORAL["Self"]
    if skill.get("Strike") is not None or kind in ("strike", "provoke"):
        return MORAL["Enemy"]
    if skill.get("Cleanse"):
        return MORAL["FriendWithMe"]
    if kind == "sight_party":
        return MORAL["PartyAll"]
    return MORAL["Self"]


def range_of(skill, kind, extra):
    if "range" in extra:
        return extra["range"]
    field, spell = skill.get("Field"), skill.get("Spell")
    if field is not None:
        return 0 if field.get("AroundCaster") else RANGE_FIELD
    if spell is not None:
        return RANGE_FAR_SPELL if spell.get("Far") else RANGE_CLOSE_SPELL
    if skill.get("Strike") is not None:
        return RANGE_MELEE
    if skill.get("Curse") is not None:
        return CURSE_RANGE[skill["Class"]]
    if skill.get("Revive") is not None:
        return RANGE_REVIVE
    heal, buff = skill.get("Heal"), skill.get("Buff")
    if (heal is not None and heal.get("Shape") in (None, "Single", "Ground")) or (buff or {}).get("Ally") \
            or skill.get("Cleanse"):
        return RANGE_SUPPORT
    return 0


def monster_skill(entry):
    sid = entry["id"]
    magic = magic_row(sid, entry["name"], entry["description"])
    magic.update(CastTime=entry["castTenths"], ReCastTime=entry["cooldownTenths"], Range=entry["range"],
                 ItemGroup=NO_WEAPON_NEEDED, TargetEffect=PRESENT)
    rows = {}
    magic_type = entry["magicType"]
    magic["Type1"] = magic_type
    if magic_type == MELEE:
        magic["Moral"] = MORAL["Enemy"]
        rows[1] = type1_row(sid, entry["hit"], entry["addDamage"])
    elif magic_type == RANGED:
        magic["Moral"] = MORAL["Enemy"]
        magic["FlyingEffect"] = PRESENT
        rows[2] = type2_row(sid, entry["addDamage"], 0)
    elif magic_type == OVER_TIME:
        heals = entry["use"] == "Magic3"
        magic["Moral"] = MORAL["FriendWithMe"] if heals else MORAL["Enemy"]
        if not heals:
            magic["FlyingEffect"] = PRESENT
        rows[3] = type3_row(sid, first=entry["amount"], attribute=ATTRIBUTE[entry["element"]], radius=entry["radius"])
    else:
        magic["Moral"] = MORAL["Enemy"]
        magic["SuccessRate"] = {"Stun": 60, "Root": 70}.get(entry["curse"], 75) + (10 if entry["boss"] else 0)
        rows[4] = curse_row(sid, {"Kind": entry["curse"], "Duration": entry["duration"],
                                  "Amount": entry["curseAmount"]})
    return magic, rows


def item_skill(entry):
    sid = entry["id"]
    magic = magic_row(sid, entry["name"], entry["description"])
    magic.update(UseItem=entry["item"], ItemGroup=NO_WEAPON_NEEDED, Moral=MORAL["Self"], TargetEffect=PRESENT)
    rows = {}
    kind = entry["kind"]
    if kind in ("hp_potion", "mp_potion"):
        magic["Type1"] = OVER_TIME
        rows[3] = type3_row(sid, direct=HEALTH if kind == "hp_potion" else MANA, first=entry["amount"])
    elif kind == "town_scroll":
        magic.update(Type1=WARP, CastTime=30)
        rows[8] = {"Id": sid, "Target": SELF_TARGET, "Radius": 0, "WarpType": BIND_POINT, "ExpRecover": 0,
                   "KickDistance": 0}
    else:
        magic["Type1"] = BUFF
        row = neutral_buff(sid)
        row.update(BuffType=entry["buffType"], Duration=entry["duration"])
        if "ac" in entry:
            row["Ac"] = entry["ac"]
        if "attack" in entry:
            row["Attack"] = entry["attack"]
        if "maxHp" in entry:
            row["MaxHP"] = entry["maxHp"]
        rows[4] = row
    return magic, rows


CLIENT_TYPE_KEYS = {
    1: [("hit", "Hit"), ("hitType", "HitType"), ("hitRate", "HitRate"), ("addDamage", "AddDamage")],
    2: [("hitType", "HitType"), ("hitRate", "HitRate"), ("addDamage", "AddDamage"), ("addRange", "AddRange"),
        ("needArrow", "NeedArrow")],
    3: [("directType", "DirectType"), ("firstDamage", "FirstDamage"), ("timeDamage", "TimeDamage"),
        ("duration", "Duration"), ("attribute", "Attribute"), ("radius", "Radius")],
    4: [("buffType", "BuffType"), ("duration", "Duration"), ("radius", "Radius")],
}


def client_skill(magic, rows):
    out = {
        "name": magic["EnName"], "desc": magic["Description"], "type1": magic["Type1"], "type2": magic["Type2"],
        "moral": magic["Moral"], "level": magic["SkillLevel"], "tree": magic["Skill"], "msp": magic["Msp"],
        "hp": magic["Hp"], "sp": magic["Sp"], "itemGroup": magic["ItemGroup"], "useItem": magic["UseItem"],
        "cast": magic["CastTime"], "recast": magic["ReCastTime"], "success": magic["SuccessRate"],
        "range": magic["Range"], "etc": magic["Etc"], "needWeapon": 0, "needItem": 0, "cooldownGroup": 0,
    }
    for number in sorted(rows):
        for key, field in CLIENT_TYPE_KEYS.get(number, []):
            out[key] = rows[number][field]
    primary = rows.get(magic["Type1"]) or (rows[min(rows)] if rows else {})
    out["effect"] = primary
    return out


def write_rows(path, rows):
    text = "[\n" + ",\n".join("  " + json.dumps(row, ensure_ascii=False) for row in rows) + "\n]\n"
    path.write_text(text, encoding="utf-8", newline="\n")


def build():
    catalog = json.loads(SKILLS.read_text(encoding="utf-8-sig"))
    src = build_items.load_source()
    built = [catalog_skill(skill) for skill in catalog]
    built += [monster_skill(entry) for entry in monster_skills.load()]
    built += [item_skill(entry) for entry in build_items.item_skill_definitions(src)]
    ids = [magic["Id"] for magic, _ in built]
    if len(ids) != len(set(ids)):
        raise ValueError("a skill id is used twice")
    built.sort(key=lambda pair: pair[0]["Id"])
    for key, (magic, _) in enumerate(built, start=1):
        magic["TargetEffect"] = key if magic["TargetEffect"] else 0
        magic["FlyingEffect"] = key if magic["FlyingEffect"] else 0
    return built


def main():
    built = build()
    write_rows(SEED / "Magic.json", [magic for magic, _ in built])
    for number, name in TYPE_FILES.items():
        write_rows(SEED / name, [rows[number] for _, rows in built if number in rows])
    client = {str(magic["Id"]): client_skill(magic, rows) for magic, rows in built}
    CLIENT.mkdir(parents=True, exist_ok=True)
    (CLIENT / "skills.json").write_text(json.dumps(client, ensure_ascii=False, separators=(",", ":")) + "\n",
                                        encoding="utf-8", newline="\n")
    counts = {name: sum(1 for _, rows in built if number in rows) for number, name in TYPE_FILES.items()}
    print(f"magic {len(built)}, {counts}")


if __name__ == "__main__":
    main()
